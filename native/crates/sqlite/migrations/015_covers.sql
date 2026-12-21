CREATE TABLE artwork(
 source_id TEXT NOT NULL REFERENCES sources(id),path TEXT NOT NULL,last_seen TEXT NOT NULL REFERENCES scans(op),
 PRIMARY KEY(source_id,path));
CREATE TABLE source_covers(
 source_id TEXT PRIMARY KEY NOT NULL REFERENCES sources(id),asset_id TEXT REFERENCES assets(id),
 evidence BLOB,revision INTEGER NOT NULL);
CREATE TABLE cover_changes(
 operation TEXT PRIMARY KEY NOT NULL,source_id TEXT NOT NULL REFERENCES sources(id),asset_id TEXT,
 expected INTEGER NOT NULL,asset_revision INTEGER);
