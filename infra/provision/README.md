# Package download proxy

Run Squid on a clean Rocky Linux 10 server. Build machines connect over SSH and send HTTPS package requests through Squid. Registry URLs, lockfiles, TLS verification and ecosystem integrity checks stay in place. Squid logs connection destinations and tunnels encrypted traffic without caching it.

## 1. Prepare the clean server

Use the hosting provider's web or serial console for this step so you can recover access if SSH or the firewall needs adjustment. In the provider firewall, allow inbound TCP 22 from your workstation and build machines. Allow outbound DNS and HTTP/HTTPS for system updates and package downloads. The proxy port stays on server loopback.

On **your workstation**, generate an administrator key. Reuse an existing key if you have one and adjust the key path in the later commands. Copy the single line printed by the second command.

```bash
ssh-keygen -t ed25519 -f ~/.ssh/knightfight-admin -C knightfight-admin
cat ~/.ssh/knightfight-admin.pub
```

In the **provider console**, log in as root or use `sudo -i` with the provider's initial account. Run each command and check its result before proceeding. These commands use `kfadmin` as the administrator login.

```bash
cat /etc/rocky-release
ip -brief address
dnf upgrade -y
dnf install -y openssh-server sudo firewalld curl policycoreutils
useradd --create-home --groups wheel kfadmin
passwd kfadmin
install -d -o kfadmin -g kfadmin -m 0700 /home/kfadmin/.ssh
read -r -p 'Paste the workstation administrator public key and press Enter: ' ADMIN_PUBKEY
printf '%s\n' "$ADMIN_PUBKEY" > /home/kfadmin/.ssh/authorized_keys
unset ADMIN_PUBKEY
chown kfadmin:kfadmin /home/kfadmin/.ssh/authorized_keys
chmod 0600 /home/kfadmin/.ssh/authorized_keys
restorecon -RF /home/kfadmin/.ssh
ssh-keygen -A
sshd -t
systemctl enable --now sshd firewalld
firewall-cmd --get-active-zones
```

Choose the zone shown for the interface used by the workstation. In this example it is `public`. If the command lists no active interface zones, get the default zone with `firewall-cmd --get-default-zone` and use that value. The password set above is used by `sudo`.

```bash
SSH_ZONE=public
firewall-cmd --permanent --zone="$SSH_ZONE" --add-service=ssh
firewall-cmd --reload
firewall-cmd --zone="$SSH_ZONE" --query-service=ssh
ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
```

From the **workstation**, use the server IP supplied by the provider. Compare the fingerprint presented by SSH with the console output, then verify key login and sudo. Keep the provider console open for recovery.

```bash
PROXY_HOST=SERVER_IP
ssh -t -o IdentitiesOnly=yes -o PreferredAuthentications=publickey \
  -i ~/.ssh/knightfight-admin "kfadmin@$PROXY_HOST" 'sudo -v'
```

If the update installed a new kernel, reboot from the provider console with `systemctl reboot` and repeat the SSH and sudo check after the server comes back.

### Protect SSH with Fail2ban

Run these commands as root from the provider console after verifying the administrator login. Rocky Linux 10 uses EPEL for Fail2ban. The SSH jail reads the systemd journal and uses firewalld to ban IPs after five failures within ten minutes.

```bash
dnf install -y epel-release
dnf install -y fail2ban-server fail2ban-firewalld python3-systemd
cat > /etc/fail2ban/jail.d/sshd.local <<'EOF'
[sshd]
enabled = true
backend = systemd
banaction = firewallcmd-rich-rules
maxretry = 5
findtime = 10m
bantime = 1h
EOF
fail2ban-client -t
systemctl enable fail2ban
systemctl restart fail2ban
for attempt in {1..10}; do
  fail2ban-client ping >/dev/null 2>&1 && break
  sleep 1
done
fail2ban-client ping && fail2ban-client status sshd
```

The status command should show the `sshd` jail and its journal match. Open another key-based administrator session to confirm access before closing the console. If you accidentally ban your own IP, use the provider console to run `fail2ban-client set sshd unbanip YOUR_PUBLIC_IP`.

If the socket stays unavailable, run `systemctl status fail2ban --no-pager -l` and `journalctl -u fail2ban -b -n 60 --no-pager`. If the server responds to ping but `sshd` is missing, run `fail2ban-client -d | grep -F "'sshd'"` to check whether Fail2ban reads the jail from disk.

## 2. Create a key and copy the configuration

Run from the repository root on your workstation in Bash. Use the same server IP as in step 1 or a DNS name that resolves to it.

```bash
PROXY_HOST=SERVER_IP
PROXY_ADMIN=kfadmin
ssh-keygen -t ed25519 -f ~/.ssh/id_proxy_tunnel_ed25519 -C knightfight-packages
scp -i ~/.ssh/knightfight-admin infra/provision/squid.conf infra/provision/sshd-package-proxy.conf \
  ~/.ssh/id_proxy_tunnel_ed25519.pub "$PROXY_ADMIN@$PROXY_HOST:"
ssh -i ~/.ssh/knightfight-admin "$PROXY_ADMIN@$PROXY_HOST"
```

Verify the SSH host fingerprint against the hosting provider console when connecting for the first time. Use a separate key for each build machine that needs unattended access.

## 3. Install the proxy on the server

Keep the current administrator SSH session open while testing the new SSH configuration. Run these commands individually, continuing only after each succeeds.

```bash
sudo dnf install -y squid
cd ~
sudo squid -k parse -f "$PWD/squid.conf"
sudo test -e /etc/squid/squid.conf.before-package-proxy || sudo cp -a \
  /etc/squid/squid.conf /etc/squid/squid.conf.before-package-proxy
sudo install -m 0644 squid.conf /etc/squid/squid.conf
sudo systemctl enable --now squid
sudo systemctl restart squid
sudo systemctl is-active squid
sudo ss -ltnp 'sport = :3128'
```

Expect a listener on `127.0.0.1:3128`.

```bash
getent group package-proxy >/dev/null || sudo groupadd --system package-proxy
id package-proxy >/dev/null 2>&1 || sudo useradd --system --gid package-proxy \
  --create-home --home-dir /home/package-proxy --shell /sbin/nologin package-proxy
sudo install -d -o package-proxy -g package-proxy -m 0700 /home/package-proxy/.ssh
{
  printf 'restrict,port-forwarding '
  cat id_proxy_tunnel_ed25519.pub
} | sudo tee /home/package-proxy/.ssh/authorized_keys >/dev/null
sudo chown package-proxy:package-proxy /home/package-proxy/.ssh/authorized_keys
sudo chmod 0600 /home/package-proxy/.ssh/authorized_keys
sudo restorecon -RF /home/package-proxy/.ssh
sudo install -m 0644 sshd-package-proxy.conf /etc/ssh/sshd_config.d/60-package-proxy.conf
sudo sshd -t
sudo sshd -T -C user=package-proxy,host=localhost,addr=127.0.0.1 \
  | grep -E '^(authenticationmethods|allowtcpforwarding|permitopen|maxsessions) '
sudo systemctl reload sshd
```

Expect `publickey`, `local`, `127.0.0.1:3128` and `0`, respectively. The key installation initializes the authorized key list. To enroll more clients, append each public key as its own line with the same `restrict,port-forwarding` prefix.

## 4. Open the tunnel on the build machine

Run in a dedicated terminal and leave it open during package operations. Start this on the same machine and network namespace as the package client.

```bash
PROXY_HOST=91.84.103.246
ssh -N -T -o ExitOnForwardFailure=yes -o IdentitiesOnly=yes \
  -o ServerAliveInterval=30 -o ServerAliveCountMax=3 \
  -i ~/.ssh/id_proxy_tunnel_ed25519 \
  -L 127.0.0.1:13128:127.0.0.1:3128 "package-proxy@$PROXY_HOST"
```

In a second Bash terminal, start a subshell to keep changes scoped to this session.

```bash
bash
export https_proxy=http://127.0.0.1:13128
export HTTPS_PROXY="$https_proxy"
export http_proxy="$https_proxy" HTTP_PROXY="$https_proxy"
export no_proxy=localhost,127.0.0.1 NO_PROXY=localhost,127.0.0.1
```

In PowerShell, use the same SSH options in one command. Set the variables in the terminal running the build.

```powershell
$env:HTTPS_PROXY = 'http://127.0.0.1:13128'
$env:HTTP_PROXY = $env:HTTPS_PROXY
$env:NO_PROXY = 'localhost,127.0.0.1'
```

### Keep the tunnel running on a Linux build machine

Run these commands as the build user on a systemd-based machine. First verify the manual tunnel using the same server address and key, then stop it with Ctrl+C to free port `13128`. The service uses the verified SSH host key from that connection. For unattended startup, use a dedicated key that can authenticate without a passphrase prompt.

```bash
mkdir -p ~/.config/systemd/user
cat > ~/.config/systemd/user/knightfight-package-tunnel.service <<'EOF'
[Unit]
Description=KnightFight package proxy SSH tunnel
StartLimitIntervalSec=0

[Service]
ExecStart=/usr/bin/ssh -N -T \
    -o BatchMode=yes \
    -o StrictHostKeyChecking=yes \
    -o ExitOnForwardFailure=yes \
    -o IdentitiesOnly=yes \
    -o ServerAliveInterval=30 \
    -o ServerAliveCountMax=3 \
    -i %h/.ssh/id_proxy_tunnel_ed25519 \
    -L 127.0.0.1:13128:127.0.0.1:3128 \
    package-proxy@SERVER_IP
Restart=always
RestartSec=5s

[Install]
WantedBy=default.target
EOF
# Set this to the IP or hostname you verified with the manual tunnel.
PROXY_HOST=91.84.103.246
sed -i "s/package-proxy@SERVER_IP/package-proxy@$PROXY_HOST/" \
  ~/.config/systemd/user/knightfight-package-tunnel.service
sudo loginctl enable-linger "$(id -un)"
systemctl --user daemon-reload
systemctl --user enable --now knightfight-package-tunnel.service
curl -fsS --proxy http://127.0.0.1:13128 -o /dev/null -w '%{http_code}\n' \
  https://api.nuget.org/v3/index.json
```

Expect `200`. Keep the proxy environment variables from this step in the shell or job that runs the builds. If the request fails, check `journalctl --user -u knightfight-package-tunnel.service -n 50 --no-pager`. To stop the persistent tunnel and disable startup, run `systemctl --user disable --now knightfight-package-tunnel.service`.

## 5. Check the downloads and run package clients


In the build terminal, test real artifacts from each ecosystem. Each command should print `200`. Use `curl.exe` and `-o NUL` instead of `curl` and `-o /dev/null` in PowerShell. Squid should return `403` for the final, out-of-scope destination.

```bash
curl -fsSL -o /dev/null -w '%{http_code}\n' https://api.nuget.org/v3-flatcontainer/newtonsoft.json/13.0.3/newtonsoft.json.13.0.3.nupkg
curl -fsSL -o /dev/null -w '%{http_code}\n' https://static.crates.io/crates/itoa/itoa-1.0.15.crate
curl -fsSL -o /dev/null -w '%{http_code}\n' https://registry.npmjs.org/is-number/-/is-number-7.0.0.tgz
curl -fsSL -o /dev/null -w '%{http_code}\n' https://files.pythonhosted.org/packages/source/i/idna/idna-3.10.tar.gz
curl -fsSL -o /dev/null -w '%{http_code}\n' https://proxy.golang.org/golang.org/x/text/@v/v0.21.0.zip
curl -fsSL -o /dev/null -w '%{http_code}\n' https://sum.golang.org/lookup/golang.org/x/text@v0.21.0
curl -sS -o /dev/null -w '%{http_connect}\n' https://example.org/
```

Run the clients you use. These commands assume the default public registries and no package-specific proxy overrides.

```bash
# From the repository root
dotnet restore knights_fight.slnx
(cd kf.sdk/wrappers/rust && CARGO_REGISTRIES_CRATES_IO_PROTOCOL=sparse cargo fetch --locked)
(cd kf.web_ui && bun install --frozen-lockfile)
(cd kf.sdk/wrappers/go && GOPROXY=https://proxy.golang.org go mod download)

# Standalone npm and pip checks
smoke_dir=$(mktemp -d)
(cd "$smoke_dir" && npm pack is-number@7.0.0 && python3 -m pip download --no-cache-dir idna==3.10)
```

The Go command uses one public module proxy and keeps checksum validation enabled. On the proxy server, follow live connections with `sudo tail -f /var/log/squid/access.log`. Successful CONNECT entries typically appear as `TCP_TUNNEL/200` after connections close. Package clients can reuse their own local caches, so a restore may succeed without new log entries.

### Restore NuGet packages inside Buildx

The **Build KnightFight images** and **Publish KnightFight images** workflows configure Buildx on the `knightfight-build` runner to reach the persistent SSH tunnel on port `13128`. Keep the tunnel running on the Linux Docker host. Both workflows explicitly empty Docker's automatic HTTP, HTTPS and fallback proxy build arguments, in uppercase and lowercase. The API and bot Dockerfiles use the separate `NUGET_PROXY` argument during `dotnet restore`.

For manual builds, remove the tunnel URLs from the Docker CLI configuration for the account invoking Buildx (`${DOCKER_CONFIG:-$HOME/.docker}/config.json`, under `proxies`). Preserve registry credentials and any other settings. An APT error containing `ERR_ACCESS_DENIED` from Squid at `127.0.0.1:13128` indicates the tunnel is being applied to OS package downloads.

To test from a fresh Buildx builder on the Linux build host, run from the repository root:

```bash
docker buildx create --name kf-nuget --driver docker-container --driver-opt network=host --buildkitd-flags '--allow-insecure-entitlement network.host' --bootstrap
docker buildx build --builder kf-nuget --network=host --allow network.host --build-arg NUGET_PROXY=http://127.0.0.1:13128 --progress=plain --target build -f kf.api/Dockerfile .
docker buildx build --builder kf-nuget --network=host --allow network.host --build-arg NUGET_PROXY=http://127.0.0.1:13128 --progress=plain --target managed-build -f kf.bot/Dockerfile .
```

Create the builder once and reuse it for later commands. On the proxy server, check `sudo tail -f /var/log/squid/access.log` for `TCP_TUNNEL/200` entries to `api.nuget.org:443`. If Buildx shows the restore step as cached, add `--no-cache` to the test build. For full local images, replace the target flag with `--load -t knightfight-api:local` or `--load -t knightfight-bot:local` respectively.

## 6. Update, troubleshoot, or roll back

After editing allowed destinations on the server, validate and reload.

```bash
sudo squid -k parse
sudo systemctl reload squid
sudo journalctl -u squid -u sshd -n 80 --no-pager
```

An SSH error about forwarding can indicate a key restriction or a listener that is down. A Squid `403` means the destination or port is outside the configured allowlist. Check the access log for the hostname, including any registry redirects.

To stop using the proxy on a build machine, exit the Bash subshell or close the PowerShell session, then stop the tunnel with Ctrl+C. To take the service out of operation on a dedicated server, run the following from the administrator SSH session.

```bash
sudo truncate -s 0 /home/package-proxy/.ssh/authorized_keys
sudo systemctl disable --now squid
```

The emptied key file blocks new proxy logins and stopping Squid closes package connections. If Squid was already in use when you installed this configuration, restore its saved configuration and restart it.

```bash
sudo install -m 0644 /etc/squid/squid.conf.before-package-proxy /etc/squid/squid.conf
sudo squid -k parse
sudo systemctl restart squid
```
