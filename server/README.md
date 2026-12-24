# Online leaderboard: the server

A small program (a Cloudflare Worker) with a database (D1). It runs in your own Cloudflare account and fits into the
free plan. No credit card is needed. Without it the aim trainer works as before, only without the online board.

## Set it up

You need a GitHub account and about ten minutes. This folder must already be on GitHub, in a public repository.

1. Create a free account at <https://dash.cloudflare.com/sign-up> and confirm the e-mail address.
2. Make up an **admin password** of at least 24 characters and save it in your password manager. With it you can remove
   entries later. Never put it on GitHub.
3. Open this address in the browser, with your own GitHub name and repository name in place of `OWNER` and `REPO`:

   `https://deploy.workers.cloudflare.com/?url=https://github.com/OWNER/REPO/tree/main/server`
4. Sign in to Cloudflare and let it connect to GitHub when it asks. It makes **its own copy** of this folder as a new
   repository in your GitHub account.
5. Keep the suggested names. At `ADMIN_SECRET` enter your admin password. The deploy command must read
   `npm run deploy`; it also creates the tables.
6. Press **Create and deploy** and wait until it is finished, about two minutes.
7. Open the Worker's page and copy its address. It looks like `https://aim-trainer-board.YOUR-NAME.workers.dev`.
8. Check it: open that address with `/v1/boards/wide_flick` at the end. You should see
   `{"drill":"wide_flick","rows":[],"rank":null,"rank_limit":1000}`.
9. Create a file `online.json` with this one line and put it beside `AimTrainer.exe` (before making the installer, so
   that everybody gets it):

   `{"url": "https://aim-trainer-board.YOUR-NAME.workers.dev"}`

The address is not a secret. The admin password is.

If step 8 shows `{"error":"unavailable"}`, the tables are missing: in Cloudflare open the Worker, then **Settings**,
**Build**, set the deploy command to `npm run deploy` and start the build again.

For a button in the main README:

    [![Deploy to Cloudflare](https://deploy.workers.cloudflare.com/button)](https://deploy.workers.cloudflare.com/?url=https://github.com/OWNER/REPO/tree/main/server)

## Remove an entry or block a player

First find the player's id: open `https://YOUR-ADDRESS/v1/boards/wide_flick` in the browser (with the drill in question)
and copy the `id` in front of the name. Then open PowerShell from the start menu and paste this, with your address and the id:

```powershell
$board = "https://aim-trainer-board.YOUR-NAME.workers.dev"
$id = "the 32 characters"
$secret = Read-Host "Admin password"
function Send-Admin($what, $body) {
  Invoke-RestMethod "$board/v1/admin/$what" -Method Post -ContentType "application/json" -Headers @{ "X-Admin-Secret" = $secret } -Body ($body | ConvertTo-Json)
}
```

Now the line you need:

| What | Line |
|---|---|
| Remove one score | `Send-Admin remove @{ player = $id; drill = "wide_flick" }` |
| Remove all scores of a player | `Send-Admin remove @{ player = $id; drill = "all" }` |
| Block a player and remove their scores | `Send-Admin block @{ player = $id; blocked = $true }` |
| Allow them again | `Send-Admin block @{ player = $id; blocked = $false }` |

The board shows it after half a minute at the latest. A removed player can send new scores, a blocked one cannot. Somebody
who deletes their data on their own PC becomes a new player, so blocking stops annoying people, not determined ones.

To change the admin password: Cloudflare, your Worker, **Settings**, **Variables and Secrets**, `ADMIN_SECRET`. Under 16
characters the admin actions stay switched off.

## Delete everything

- **Only the scores and names:** Cloudflare, **Storage & databases**, **D1**, `aim-trainer-board`, **Console**. Run
  `DELETE FROM scores`, then `DELETE FROM players`.
- **The whole server:** delete the Worker (**Settings**, at the very bottom), then the database (**D1**,
  `aim-trainer-board`, **Settings**, **Delete**), then the copied repository on GitHub. Remove `online.json` from the app.

## Update it

Your server runs from the copied repository, not from this one. When drills are added or changed, run
`python toolbox\server_test.py --write-drills` here, open `src/drills.js` in the copied repository on GitHub, press the
pencil, paste the new content and commit. Cloudflare deploys it by itself. Until then the server refuses scores of drills
it does not know.

## What is stored

Per player a random id, the display name, the SHA-256 of a random secret, whether they are blocked, and how many changes
they made on their last active day. Per player and drill the best score, its accuracy and when it was reached. Names, ids
and scores are public.

No IP address is stored or logged. Cloudflare sees addresses, as with every website, and its rate limiter counts requests per
address for a minute. Request logs are switched off. Cloudflare keeps an automatic backup of the database for 7 days, so
deleted data is gone from there a week later.

## Limits of the free plan

Per day (they start again at 00:00 UTC): 100,000 requests, 5 million database rows read, 100,000 rows written. When one is
used up the server answers with errors until midnight; the app keeps waiting scores and sends them later.

| Action | Requests | Rows read | Rows written |
|---|---|---|---|
| A run that is no new best | 1 | 2 | 0 |
| A new best | 1 | about 5 | about 4 |
| Looking at a board | 1 | up to 200, then none for 30 seconds | 0 |
| Your place, if it is not in the top 100 | with the board | 1, and up to 1,000 per drill every 10 minutes | 0 |

An example: with 20 runs, 5 new bests and 10 looks at a board, a player needs about 35 requests, 20 written rows and
at most 3,000 read rows. That is enough for roughly **1,000 players a day**, and for more while the boards are short.

The server also limits: 30 writes and 90 reads a minute per internet connection, 200 changes a day per player, 2,000 new
players a day in total. The numbers are at the top of `src/index.js` and in `wrangler.jsonc`.

Scores come from the players' own PCs. The server refuses impossible values and floods, but a determined cheater can send
a believable one.

## The interface

JSON, version 1. Errors look like `{"error": "code"}`. A player is `X-Player` (32 hex digits) and `X-Player-Secret` (64 hex
digits), both made at random by the app.

| Request | Headers | Body |
|---|---|---|
| `POST /v1/scores` | player, secret | `{"drill", "score", "accuracy", "achieved", "name"}`, time in seconds since 1970 |
| `GET /v1/boards/<drill>` | player (optional, for the own place) | |
| `POST /v1/me/name` | player, secret | `{"name"}` |
| `DELETE /v1/me` | player, secret | |
| `POST /v1/admin/remove` | `X-Admin-Secret` | `{"player", "drill"}` |
| `POST /v1/admin/block` | `X-Admin-Secret` | `{"player", "blocked"}` |

Tests, without Node: `python toolbox\server_test.py` in the main repository.
