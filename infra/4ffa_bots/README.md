# 4FFA bots

Four challengers continuously queue for 4FFA. Falcon closes in and favors damage,
Bison heads for the center, Lynx seeks bonuses inside the ring, and Hare keeps
its distance and prioritizes survival.

Run from the repository root on the Docker host:

```bash
sudo bash infra/4ffa_bots/install.sh
```

The installer requires Docker Compose and Python 3. It generates credentials
under the gitignored bots directory and reuses them on subsequent runs.
The default API is https://knights-fight.ru/api with UDP on port 5050.
The image must include the strategy-aware 4FFA runner. Set BOT_IMAGE in the
installer environment to select a published build.
