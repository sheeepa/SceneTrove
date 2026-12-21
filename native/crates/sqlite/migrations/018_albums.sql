-- A source is an authorization, a pack is a presentation boundary within it.
CREATE TABLE scan_markers(
 source_id TEXT NOT NULL REFERENCES sources(id),path TEXT NOT NULL,kind TEXT NOT NULL,
 identity BLOB NOT NULL,last_seen TEXT NOT NULL REFERENCES scans(op),
 PRIMARY KEY(source_id,path));
CREATE TABLE albums(
 id TEXT PRIMARY KEY,source_id TEXT NOT NULL REFERENCES sources(id),
 anchor BLOB,path TEXT NOT NULL,label TEXT NOT NULL,reason TEXT NOT NULL,
 uncertain INTEGER NOT NULL,live INTEGER NOT NULL,revision INTEGER NOT NULL,
 UNIQUE(source_id,anchor));
CREATE INDEX album_location ON albums(source_id,path,live);
CREATE TABLE album_members(
 asset_id TEXT PRIMARY KEY REFERENCES assets(id),pack_id TEXT NOT NULL REFERENCES albums(id),
 physical TEXT NOT NULL,verified INTEGER NOT NULL);
CREATE INDEX album_assets ON album_members(pack_id,asset_id);
CREATE INDEX physical_members ON album_members(physical,asset_id);
CREATE TABLE album_art(
 pack_id TEXT NOT NULL REFERENCES albums(id),path TEXT NOT NULL,
 PRIMARY KEY(pack_id,path));
CREATE TABLE album_covers(
 pack_id TEXT PRIMARY KEY REFERENCES albums(id),asset_id TEXT REFERENCES assets(id),
 evidence BLOB,revision INTEGER NOT NULL);
CREATE TABLE album_pins(
 operation TEXT PRIMARY KEY,pack_id TEXT NOT NULL REFERENCES albums(id),asset_id TEXT,expected INTEGER NOT NULL,asset_revision INTEGER);
CREATE TABLE album_adoption(
 source_id TEXT PRIMARY KEY REFERENCES sources(id),result TEXT NOT NULL);
