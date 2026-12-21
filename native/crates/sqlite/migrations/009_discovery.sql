CREATE TABLE scans(
 op TEXT PRIMARY KEY, source_id TEXT NOT NULL REFERENCES sources(id),
 revision INTEGER NOT NULL, step INTEGER NOT NULL, seen INTEGER NOT NULL,
 updated INTEGER NOT NULL, blocked INTEGER NOT NULL, phase TEXT NOT NULL);
CREATE TABLE discovered(
 source_id TEXT NOT NULL REFERENCES sources(id), object_key TEXT NOT NULL,
 asset_id TEXT REFERENCES assets(id), bytes INTEGER NOT NULL,
 stamp BLOB NOT NULL, problem TEXT, last_seen TEXT NOT NULL REFERENCES scans(op),
 PRIMARY KEY(source_id,object_key));
CREATE INDEX by_pass ON discovered(source_id,last_seen);
CREATE INDEX discovered_asset ON discovered(asset_id);
