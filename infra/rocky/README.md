# KnightFight on Rocky Linux 9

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
./prepare
sed -i 's/"18083:8080/"127.0.0.1:18083:8080/' docker-compose.yml
docker compose config
```

Confirm in the rendered configuration that the proxy port has `host_ip: 127.0.0.1`. The offline installer includes an image archive. Load it before starting Compose.

```bash
docker load -i harbor.v*.tar.gz
docker compose up -d
curl -i https://registry.knights-fight.ru/v2/
```

Expect HTTP 401 with a Bearer authentication challenge pointing to the public HTTPS hostname. Sign in to Harbor, create a private project called `knightfight`, and create separate project robot accounts for build pushes and deploy pulls. Harbor requires pull permission alongside push. Save credentials in the build and deployment secret stores.

In the project's retention settings, add a rule covering all repositories that retains the **five most recently pushed** artifacts matching `build-*`. Use one unique build tag per artifact and avoid moving tags. Preview the rule with a dry run before scheduling it daily. Schedule garbage collection separately after retention. Test both actions with six disposable builds before relying on them. Keep the running release within the five retained builds so it remains pullable after a restore. A scheduled retention run may temporarily leave more than five builds.

## 4. Publish and deploy a release

On the build server, run the repository checks, log in with the push account, then build from the repository root. Replace the example build ID with a unique release ID. Publish both images successfully before starting deployment.

```bash
registry=registry.knights-fight.ru/knightfight
tag=build-20261209-001
docker build -f kf.api/Dockerfile -t "$registry/kf.api:$tag" .
docker build -f kf.web_ui/Dockerfile -t "$registry/kf.web_ui:$tag" .
docker push "$registry/kf.api:$tag"
docker push "$registry/kf.web_ui:$tag"
```

Back on Rocky, copy `compose.yaml` and `backup.sh` from this directory to `/srv/knightfight`. Log in with the pull account. Create `/srv/knightfight/deploy.env` as a root-only file with the following values. Use a generated hexadecimal password so it can be used in the database connection string without escaping.

```dotenv
POSTGRES_PW=<output of openssl rand -hex 32>
APP_IMAGE=registry.knights-fight.ru/knightfight/kf.api:build-20261209-001
WEB_IMAGE=registry.knights-fight.ru/knightfight/kf.web_ui:build-20261209-001
```

```bash
cd /srv/knightfight
chmod 0600 deploy.env
docker compose --env-file deploy.env pull
docker compose --env-file deploy.env up -d --wait
curl -fsS https://knights-fight.ru/ >/dev/null
curl -fsS 'https://knights-fight.ru/api/leaderboard?limit=1'
```

From a separate machine, verify that a challenger can play over UDP 5050. To roll back application images, set both image references to the same retained build ID and repeat the deployment commands. Check database migration compatibility before rolling back.

## 5. Back up to the second server

Set up a dedicated SSH key and verify the backup server host key and destination permissions. The archive contains credentials, TLS keys, and database data. Restrict access to it and store it on encrypted backup storage.

Run once from the Rocky host after both stacks are running. This is a cold backup and interrupts the game and registry while the local archive is created. Stop deployment jobs during that window. Allow local disk space for a full compressed copy.

```bash
bash /srv/knightfight/backup.sh backup-user@backup-host:/backups/knightfight/
```

Confirm the remote archive exists and can be listed with `tar -tzf`. Then schedule the same command as root during a maintenance window, for example at 03:00 host time, and monitor the job for failures. Set archive retention on the backup host separately from Harbor retention.

To rehearse restoration, use an isolated Rocky host with compatible Docker and Harbor versions. Restore the archive at the same absolute paths with numeric owners and SELinux metadata. Load the Harbor installer images if necessary, start Harbor first, log in with a pull account, pull the two recorded game images, and start KnightFight. Verify registry pulls, the game homepage, and the leaderboard using test DNS before depending on these backups.
