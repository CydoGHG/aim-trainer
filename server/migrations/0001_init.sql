-- One row per player. hash = SHA-256 of the player's secret; the secret itself is never stored.
-- day and changes count how much a player changed today.
CREATE TABLE players (
	id TEXT PRIMARY KEY,
	hash TEXT NOT NULL,
	name TEXT NOT NULL,
	blocked INTEGER NOT NULL DEFAULT 0,
	day INTEGER NOT NULL DEFAULT 0,
	changes INTEGER NOT NULL DEFAULT 0
) WITHOUT ROWID;

-- One row per player and drill: the best score. score and accuracy are in tenths, achieved in seconds since 1970.
CREATE TABLE scores (
	player TEXT NOT NULL,
	drill TEXT NOT NULL,
	score INTEGER NOT NULL,
	accuracy INTEGER NOT NULL,
	achieved INTEGER NOT NULL,
	PRIMARY KEY (player, drill)
) WITHOUT ROWID;

-- The order of a board: highest score, then who had it first.
CREATE INDEX board ON scores (drill, score DESC, achieved, player);

-- New players per day, so that a flood cannot fill the database.
CREATE TABLE days (
	day INTEGER PRIMARY KEY,
	players INTEGER NOT NULL
);
