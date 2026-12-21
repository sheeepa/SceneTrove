CREATE TABLE jobs(
 asset_id TEXT PRIMARY KEY REFERENCES assets(id), revision INTEGER NOT NULL,
 evidence BLOB NOT NULL, algorithm INTEGER NOT NULL, component INTEGER NOT NULL DEFAULT 1,
 state TEXT NOT NULL, error TEXT NOT NULL DEFAULT '', attempts INTEGER NOT NULL DEFAULT 0,
 generation INTEGER NOT NULL DEFAULT 0, until INTEGER NOT NULL DEFAULT 0, scope INTEGER NOT NULL DEFAULT 0,
 ready INTEGER NOT NULL DEFAULT 0);
CREATE TABLE attempts(asset_id TEXT NOT NULL REFERENCES jobs(asset_id), generation INTEGER NOT NULL,
 state TEXT NOT NULL, error TEXT NOT NULL DEFAULT '', PRIMARY KEY(asset_id,generation));
CREATE INDEX job_queue ON jobs(state,ready,asset_id);
