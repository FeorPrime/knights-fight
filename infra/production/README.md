# KnightFight production runbook

Run the server commands as root over SSH. Copy this directory to the server and run the commands from that copy. Both public names must resolve to this host. These instructions use IPv4. Allow TCP 80 and 443 and UDP 5050 at the hosting provider as well as in firewalld. Keep SSH open.

## 1. Install Docker and nginx

```bash
dnf upgrade -y
dnf install -y dnf-plugins-core epel-release nginx firewalld rsync policycoreutils-python-utils
dnf install -y certbot
dnf config-manager --add-repo https://download.docker.com/linux/centos/docker-ce.repo
dnf install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
systemctl enable --now firewalld docker
firewall-cmd --permanent --add-service=http
firewall-cmd --permanent --add-service=https
firewall-cmd --permanent --add-port=5050/udp
firewall-cmd --reload
setsebool -P httpd_can_network_connect 1
install -d -m 0700 /srv/harbor /srv/knightfight
install -d /var/www/acme
```

## 2. Issue the certificate and configure nginx

Load the HTTP-only server block while requesting the first certificate. Use your own email address when prompted.

```bash
awk 'NR > 1 && /^server [{]/ { exit } { print }' nginx.conf > /etc/nginx/conf.d/knightfight.conf
nginx -t && systemctl enable --now nginx
certbot certonly --webroot -w /var/www/acme --cert-name knights-fight.ru \
  -d knights-fight.ru -d registry.knights-fight.ru
install -m 0644 nginx.conf /etc/nginx/conf.d/knightfight.conf
nginx -t && systemctl reload nginx
install -d /etc/letsencrypt/renewal-hooks/deploy
printf '#!/bin/sh\nsystemctl reload nginx\n' > /etc/letsencrypt/renewal-hooks/deploy/reload-nginx
chmod 0755 /etc/letsencrypt/renewal-hooks/deploy/reload-nginx
systemctl enable --now certbot-renew.timer
certbot renew --dry-run
```

## 3. Install Harbor

Download a pinned, supported Harbor offline installer for your server from the [official releases](https://github.com/goharbor/harbor/releases) and verify the release checksum. Extract it and move the extracted `harbor` directory to `/srv/harbor/install`. Work from that directory.

```bash
cd /srv/harbor/install
cp harbor.yml.tmpl harbor.yml
chmod 0600 harbor.yml
```

Edit the existing settings in `harbor.yml` to match the following values. Remove the template's entire `https` block because host nginx terminates TLS. Replace both the Harbor administrator and internal database password defaults with separate generated secrets before installation.

```yaml
hostname: registry.knights-fight.ru
http:
  port: 18083
external_url: https://registry.knights-fight.ru
data_volume: /srv/harbor/data
```

Generate Harbor's Compose file before starting it. Change the generated proxy port mapping from `18083:8080` to `127.0.0.1:18083:8080`, retaining any existing protocol suffix. Harbor regeneration during upgrades can overwrite this mapping, so check it every time before starting the stack.

```bash
docker load -i harbor.v*.tar.gz
./prepare
sed -i 's/"18083:8080/"127.0.0.1:18083:8080/' docker-compose.yml
docker compose config
```

Confirm in the rendered configuration that the proxy port has `host_ip: 127.0.0.1`. Check this before starting Compose.

```bash
docker compose up -d
curl -i https://registry.knights-fight.ru/v2/
```

Expect HTTP 401 with a Bearer challenge for the public HTTPS hostname. Create the private project knights-fight, a push/pull robot for GitHub Actions and a pull-only robot for production. Set HARBOR_USERNAME and HARBOR_TOKEN in the harbor-publish environment. Retain the inputs-* tags for deployed and rollback digests and preview retention rules before enabling garbage collection.

## 4. Deploy from Harbor

Disable the legacy cron entry marked `knightfight-auto-update`. Inventory the live database mount and PostgreSQL major before cutover. The production project is `knightfight` and expects PostgreSQL 18 at `/srv/knightfight/postgres`. For a different mount or major, dump using the old database's tools and restore into the new stack. Preserve the original storage and stop the old stack before switching ingress or UDP.

Install `compose.yaml` and `backup.sh` from this directory under `/srv/knightfight`. Log in to Harbor with the pull-only robot. Create `/srv/knightfight/deploy.env` with mode 0600. Keep the current database password for an existing mount. For a fresh database use `openssl rand -hex 32`. Use `APP_IMAGE` and `WEB_IMAGE` from the successful Actions run's `published-images.txt`.

```dotenv
POSTGRES_PW=<database password>
APP_IMAGE=registry.knights-fight.ru/knights-fight/api@sha256:<api digest>
WEB_IMAGE=registry.knights-fight.ru/knights-fight/web@sha256:<web digest>
```

```bash
cd /srv/knightfight
kf=(docker compose --env-file deploy.env -f compose.yaml)
"${kf[@]}" config --quiet
"${kf[@]}" pull api web
"${kf[@]}" up -d --wait db
```

On an existing installation, leave the running database in place during application releases. Save the previous release configuration before editing the digests. For an API update, schedule maintenance, let live matches finish and stop the API before the snapshot. The candidate API applies migrations at startup.

```bash
"${kf[@]}" stop api &&
  bash /srv/knightfight/backup.sh backup-user@sequoia /backups/knightfight
```

Provision the remote directory and dedicated SSH key first. Verify the host key and keep the storage outside the CI runner's reach. If the snapshot fails, restore the old image references and resume the previous API. After verification, start the candidate.

```bash
"${kf[@]}" up -d --no-deps --no-build --wait api web
curl -fsS https://knights-fight.ru/ >/dev/null
curl -fsS 'https://knights-fight.ru/api/leaderboard?limit=1'
```

Check SSE through nginx and play a match from an external bot over UDP 5050. Record the release and its snapshot together. For a web-only release, update only `web`. Roll back to the prior image digests if the old API supports the migrated schema. Otherwise stop writes and restore the snapshot into a fresh database before switching back. A restore discards subsequent writes.

### Apply subsequent releases

Copy update.sh to the production host over SSH, then install it beside backup.sh.
Download published-images.txt from the successful GitHub Actions run and copy
it to the production host. Run the update as root.

```bash
sudo install -m 0750 "$HOME/update.sh" /srv/knightfight/update.sh
sudo bash /srv/knightfight/update.sh "$HOME/published-images.txt"
```

An API change stops the API immediately and verifies the PostgreSQL dump on
sequoia before starting the candidate. A web-only change leaves the API running.
The updater checks container state, restart counts and repeated HTTP responses.
On failure it stops the changed services, restores the verified Sequoia dump
for an API change, and verifies the previous images. It preserves the failed
database under a separate name and skips the rejected image pair on later polls.
If recovery fails, releases/pending points to the release record and blocks
further deployments. Clear it only after recovering and verifying service.
Public traffic remains enabled during verification. Restoring the snapshot
discards writes accepted after it was taken.

### Manually roll back the previous deployment

Run as deployadmin on production after at least one deployment with the new updater.

```bash
# Web-only rollback
sudo -H bash /srv/knightfight/update.sh --rollback

# API rollback with explicit confirmation of database restoration
sudo -H bash /srv/knightfight/update.sh --rollback --restore-db
```

An API rollback takes a fresh verified backup before restoring the previous
deployment's snapshot. Keep both dumps available on Sequoia. If releases/pending
already exists, inspect the recorded failure before taking recovery action.

## 5. Recover after losing the host

Run the same backup script with the API running for routine PostgreSQL backups. It uploads the dump and verifies its checksum on the build server. Replicate verified backups to independent encrypted storage. Save release references and deployment credentials separately in protected storage.

1. Provision the replacement with section 1. Retrieve the logical dump, checksum, compatible release digests and credentials.
2. Set up nginx and TLS using section 2. If you lost the registry host, install Harbor using section 3 and republish the matching release or pull the recorded images from an independent mirror.
3. Start only db on an empty PostgreSQL data directory. Verify the dump checksum before restoring:

   ```bash
   (cd /path/to && sha256sum -c snapshot.dump.sha256)
   "${kf[@]}" exec -T db pg_restore --exit-on-error --single-transaction -U kf_user -d kf_db < /path/to/snapshot.dump
   ```

4. Pull the images compatible with the restored schema and start API and web. Before DNS cutover, use a temporary registry hostname override or the independent registry. Test HTTPS against the new IP with `curl --resolve`, verify representative matches and challengers, and test SSE and UDP. Use DNS validation if reissuing TLS before cutover.
5. Switch DNS, re-enable backups and verify the first off-host copy. If the registry robot credentials changed, update GitHub's `harbor-publish` environment and verify the next publish. To rebuild a lost build server, install Docker and Buildx, register a new repository runner with the `knightfight-build` label, run the manual image build and revoke the old runner registration.

GitHub Actions publishes releases to Harbor. The production timer applies them
using the same updater as manual deployments.
