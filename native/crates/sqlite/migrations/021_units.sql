CREATE TABLE raw_extents(
 asset_id TEXT NOT NULL, revision INTEGER NOT NULL, x REAL NOT NULL,y REAL NOT NULL,z REAL NOT NULL,
 PRIMARY KEY(asset_id,revision),FOREIGN KEY(asset_id,revision) REFERENCES exchange(asset_id,revision) ON DELETE CASCADE);
CREATE TABLE unit_decisions(
 operation TEXT NOT NULL UNIQUE,asset_id TEXT NOT NULL,revision INTEGER NOT NULL,content BLOB NOT NULL,
 catalog INTEGER NOT NULL,unit TEXT NOT NULL,
 FOREIGN KEY(asset_id,revision) REFERENCES file_history(asset_id,revision));
CREATE INDEX known_unit ON unit_decisions(asset_id,content,catalog DESC);
