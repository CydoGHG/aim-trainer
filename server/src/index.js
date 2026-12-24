// Online leaderboard of the aim trainer. See ../README.md.
// Nothing here logs, and answers never say more than a short error code.
import { Refuse, checkDrill, checkId, checkName, checkScore, readBody } from "./check.js";

const TOP = 100;
const RANK_LIMIT = 1000; // places are told up to here
const BOARD_MS = 30000;
const PLACES_MS = 600000;
const CHANGES_PER_DAY = 200; // per player: new bests and renames
const NEW_PLAYERS_PER_DAY = 2000; // for everybody together

// Lives as long as this copy of the Worker does. Losing it only costs a few database reads.
const cache = new Map();

export default {
	async fetch(request, env) {
		try {
			return await route(request, env);
		} catch (e) {
			if (e instanceof Refuse) return answer(e.status, { error: e.code });
			return answer(503, { error: "unavailable" });
		}
	},
};

async function route(request, env) {
	const path = new URL(request.url).pathname;
	const method = request.method;
	const board = /^\/v1\/boards\/([a-z0-9_]{1,64})$/.exec(path);
	if (board) {
		if (method !== "GET") throw new Refuse(405, "bad_method");
		await limit(env.READS, request);
		return getBoard(request, env, board[1]);
	}
	const action = {
		"POST /v1/scores": submit,
		"POST /v1/me/name": rename,
		"DELETE /v1/me": deleteMe,
		"POST /v1/admin/remove": adminRemove,
		"POST /v1/admin/block": adminBlock,
	}[method + " " + path];
	if (!action) throw new Refuse(404, "not_found");
	if (path.startsWith("/v1/admin/")) {
		await limit(env.ADMINS, request);
		await checkAdmin(request, env);
	} else {
		await limit(env.WRITES, request);
	}
	return action(request, env);
}

// ---- players ----

async function submit(request, env) {
	const { id, hash } = await credentials(request);
	const body = await readBody(request, ["drill", "score", "accuracy", "achieved", "name"]);
	const now = Math.floor(Date.now() / 1000);
	const s = checkScore(body, now);
	const name = checkName(body.name);
	const day = Math.floor(now / 86400);

	const old = await env.DB.prepare(
		"SELECT p.hash, p.blocked, p.day, p.changes, s.score FROM players p " +
			"LEFT JOIN scores s ON s.player = p.id AND s.drill = ?2 WHERE p.id = ?1",
	)
		.bind(id, s.drill)
		.first();

	const work = [];
	if (old) {
		checkOwner(old, hash);
		if (old.score !== null && old.score >= s.score) return answer(200, { best: false });
		checkChanges(old, day);
		work.push(changePlayer(env, id, hash, name, day));
	} else {
		const today = await env.DB.prepare("SELECT players FROM days WHERE day = ?1").bind(day).first();
		if (today && today.players >= NEW_PLAYERS_PER_DAY) throw new Refuse(503, "busy");
		work.push(
			env.DB.prepare(
				"INSERT INTO players (id, hash, name, day, changes) VALUES (?1, ?2, ?3, ?4, 1) ON CONFLICT (id) DO NOTHING",
			).bind(id, hash, name, day),
			env.DB.prepare(
				"INSERT INTO days (day, players) VALUES (?1, 1) ON CONFLICT (day) DO UPDATE SET players = players + 1",
			).bind(day),
			env.DB.prepare("DELETE FROM days WHERE day < ?1").bind(day),
		);
	}
	// Owner and best score are checked again here: two requests can arrive at the same moment.
	work.push(
		env.DB.prepare(
			"INSERT INTO scores (player, drill, score, accuracy, achieved) " +
				"SELECT id, ?3, ?4, ?5, ?6 FROM players WHERE id = ?1 AND hash = ?2 AND blocked = 0 " +
				"ON CONFLICT (player, drill) DO UPDATE SET score = excluded.score, accuracy = excluded.accuracy, " +
				"achieved = excluded.achieved WHERE excluded.score > scores.score",
		).bind(id, hash, s.drill, s.score, s.accuracy, s.achieved),
	);
	await env.DB.batch(work);
	cache.delete("board " + s.drill);
	return answer(200, { best: true });
}

async function rename(request, env) {
	const { id, hash } = await credentials(request);
	const name = checkName((await readBody(request, ["name"])).name);
	const old = await player(env, id);
	if (!old) throw new Refuse(404, "unknown_player");
	checkOwner(old, hash);
	if (old.name !== name) {
		const day = Math.floor(Date.now() / 86400000);
		checkChanges(old, day);
		await changePlayer(env, id, hash, name, day).run();
		forgetBoards();
	}
	return answer(200, { name });
}

/** Also works for blocked players. Unknown players get a yes: there is nothing left to delete. */
async function deleteMe(request, env) {
	const { id, hash } = await credentials(request);
	const old = await player(env, id);
	if (old) {
		if (!same(old.hash, hash)) throw new Refuse(403, "wrong_secret");
		await env.DB.batch([
			env.DB.prepare("DELETE FROM scores WHERE player = ?1").bind(id),
			env.DB.prepare("DELETE FROM players WHERE id = ?1").bind(id),
		]);
		forgetBoards();
	}
	return answer(200, { deleted: true });
}

function player(env, id) {
	return env.DB.prepare("SELECT hash, name, blocked, day, changes FROM players WHERE id = ?1").bind(id).first();
}

function changePlayer(env, id, hash, name, day) {
	return env.DB.prepare(
		"UPDATE players SET name = ?3, changes = CASE WHEN day = ?4 THEN changes + 1 ELSE 1 END, day = ?4 WHERE id = ?1 AND hash = ?2",
	).bind(id, hash, name, day);
}

function checkOwner(row, hash) {
	if (!same(row.hash, hash)) throw new Refuse(403, "wrong_secret");
	if (row.blocked) throw new Refuse(403, "blocked");
}

function checkChanges(row, day) {
	if (row.day === day && row.changes >= CHANGES_PER_DAY) throw new Refuse(429, "too_many");
}

// ---- boards ----

async function getBoard(request, env, drill) {
	checkDrill(drill);
	const me = request.headers.get("X-Player");
	if (me !== null) checkId(me);
	const rows = await cached("board " + drill, BOARD_MS, async () => {
		const r = await env.DB.prepare(
			"SELECT s.player AS id, p.name, s.score, s.accuracy, s.achieved FROM scores s JOIN players p ON p.id = s.player " +
				"WHERE s.drill = ?1 ORDER BY s.score DESC, s.achieved, s.player LIMIT ?2",
		)
			.bind(drill, TOP)
			.all();
		return r.results.map((x) => ({ ...x, score: x.score / 10, accuracy: x.accuracy / 10 }));
	});
	let rank = null;
	if (me !== null) {
		const at = rows.findIndex((r) => r.id === me);
		if (at >= 0) rank = at + 1;
		else if (rows.length >= TOP) rank = await findRank(env, drill, me);
	}
	return answer(200, { drill, rows, rank, rank_limit: RANK_LIMIT });
}

/**
 * The player's place, RANK_LIMIT when it is that or worse, null without a score. Counting for each player would read up
 * to RANK_LIMIT rows every time, so all share one list of the scores ahead. It may be some minutes old.
 */
async function findRank(env, drill, me) {
	const mine = await env.DB.prepare("SELECT score, achieved, player FROM scores WHERE player = ?1 AND drill = ?2").bind(me, drill).first();
	if (!mine) return null;
	const list = await cached("places " + drill, PLACES_MS, async () => {
		const r = await env.DB.prepare(
			"SELECT score, achieved, player FROM scores WHERE drill = ?1 ORDER BY score DESC, achieved, player LIMIT ?2",
		)
			.bind(drill, RANK_LIMIT)
			.all();
		return r.results;
	});
	let ahead = 0;
	for (const o of list) if (o.player !== me && isAhead(o, mine)) ahead++;
	return Math.min(ahead + 1, RANK_LIMIT);
}

function isAhead(a, b) {
	if (a.score !== b.score) return a.score > b.score;
	return a.achieved !== b.achieved ? a.achieved < b.achieved : a.player < b.player;
}

/** At most two entries per known drill, so it stays small. */
async function cached(key, ms, load) {
	const now = Date.now();
	const hit = cache.get(key);
	if (hit && hit.until > now) return hit.value;
	const value = await load();
	cache.set(key, { value, until: now + ms });
	return value;
}

/** The lists of places may stay: they hold no names and are allowed to be a little old. */
function forgetBoards() {
	for (const key of cache.keys()) if (key.startsWith("board ")) cache.delete(key);
}

// ---- the owner ----

async function checkAdmin(request, env) {
	const want = env.ADMIN_SECRET;
	const got = request.headers.get("X-Admin-Secret");
	if (typeof want !== "string" || want.length < 16 || !got || got.length > 256) throw new Refuse(403, "forbidden");
	if (!same(await sha256(want), await sha256(got))) throw new Refuse(403, "forbidden");
}

/** {player, drill}: removes one score; drill "all" removes every score of the player. */
async function adminRemove(request, env) {
	const body = await readBody(request, ["player", "drill"]);
	const id = checkId(body.player);
	// Not checked against the list: a score of a drill that no longer exists must be removable too.
	if (typeof body.drill !== "string" || body.drill.length > 64) throw new Refuse(400, "unknown_drill");
	const r = await (body.drill === "all"
		? env.DB.prepare("DELETE FROM scores WHERE player = ?1").bind(id)
		: env.DB.prepare("DELETE FROM scores WHERE player = ?1 AND drill = ?2").bind(id, body.drill)
	).run();
	forgetBoards();
	return answer(200, { removed: r.meta.changes > 0 });
}

/** {player, blocked}: blocking also removes the player's scores. */
async function adminBlock(request, env) {
	const body = await readBody(request, ["player", "blocked"]);
	const id = checkId(body.player);
	if (typeof body.blocked !== "boolean") throw new Refuse(400, "bad_fields");
	const work = [env.DB.prepare("UPDATE players SET blocked = ?2 WHERE id = ?1").bind(id, body.blocked ? 1 : 0)];
	if (body.blocked) work.push(env.DB.prepare("DELETE FROM scores WHERE player = ?1").bind(id));
	const done = await env.DB.batch(work);
	if (!done[0].meta.changes) throw new Refuse(404, "unknown_player");
	forgetBoards();
	return answer(200, { blocked: body.blocked });
}

// ---- helpers ----

async function credentials(request) {
	const id = checkId(request.headers.get("X-Player"));
	const secret = request.headers.get("X-Player-Secret");
	if (!secret || !/^[0-9a-f]{64}$/.test(secret)) throw new Refuse(400, "bad_secret");
	return { id, hash: await sha256(secret) };
}

async function sha256(text) {
	const d = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text)));
	return Array.from(d, (b) => b.toString(16).padStart(2, "0")).join("");
}

/** Compares two hashes in the same time wherever they differ. */
function same(a, b) {
	if (a.length !== b.length) return false;
	let diff = 0;
	for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
	return diff === 0;
}

/**
 * The address is only handed to Cloudflare's own counter, which forgets it after a minute. It is never stored or logged.
 * Without the binding only the limits per player and per day are left.
 */
async function limit(binding, request) {
	if (!binding) return;
	const { success } = await binding.limit({ key: network(request.headers.get("CF-Connecting-IP") || "unknown") });
	if (!success) throw new Refuse(429, "too_many");
}

/** One household usually has a whole /64 of IPv6 addresses, so these count as one. */
function network(ip) {
	if (!ip.includes(":")) return ip;
	const [head, tail] = ip.split("::");
	const h = head ? head.split(":") : [];
	const t = tail ? tail.split(":") : [];
	const zeros = tail === undefined ? 0 : Math.max(0, 8 - h.length - t.length);
	return [...h, ...Array(zeros).fill("0"), ...t].slice(0, 4).join(":");
}

function answer(status, body) {
	const headers = {
		"Content-Type": "application/json; charset=utf-8",
		"Cache-Control": "no-store",
		"X-Content-Type-Options": "nosniff",
	};
	if (status === 429) headers["Retry-After"] = "60";
	if (status === 503) headers["Retry-After"] = "600";
	return new Response(JSON.stringify(body), { status, headers });
}
