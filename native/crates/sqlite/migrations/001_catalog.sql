PRAGMA foreign_keys=ON;
CREATE TABLE profile(
 singleton INTEGER PRIMARY KEY CHECK(singleton=1),
 profile_id TEXT NOT NULL UNIQUE, scope_epoch INTEGER NOT NULL CHECK(scope_epoch>=0),
 catalog_rev INTEGER NOT NULL CHECK(catalog_rev>=0));
CREATE TABLE sources(
 id TEXT PRIMARY KEY NOT NULL, boundary BLOB NOT NULL, identity BLOB NOT NULL,
 state TEXT NOT NULL CHECK(state IN ('active','offline','disabled','review')),
 revision INTEGER NOT NULL CHECK(revision>0));
CREATE TABLE assets(
 id TEXT PRIMARY KEY NOT NULL, source_id TEXT NOT NULL REFERENCES sources(id),
 object_key TEXT NOT NULL, name TEXT NOT NULL, kind TEXT NOT NULL,
 height_mm INTEGER CHECK(height_mm>0),
 evidence BLOB NOT NULL, revision INTEGER NOT NULL CHECK(revision>0),
 state TEXT NOT NULL CHECK(state IN ('pending','available','missing','review')),
 hidden INTEGER NOT NULL DEFAULT 0 CHECK(hidden IN (0,1)));
CREATE UNIQUE INDEX live_object ON assets(source_id,object_key)
 WHERE state IN ('pending','available');
CREATE INDEX by_source_name ON assets(source_id,state,hidden,name,id);
CREATE TABLE scenes(id TEXT PRIMARY KEY NOT NULL, revision INTEGER NOT NULL
 CHECK(revision>0), title TEXT NOT NULL);
CREATE TABLE entries(
 scene_id TEXT NOT NULL REFERENCES scenes(id), asset_id TEXT NOT NULL REFERENCES assets(id),
 entry_id TEXT PRIMARY KEY NOT NULL, ordinal INTEGER NOT NULL CHECK(ordinal>=0),
 chosen INTEGER NOT NULL CHECK(chosen IN (0,1)), reviewed_evidence BLOB NOT NULL,
 UNIQUE(scene_id,asset_id), UNIQUE(scene_id,ordinal));
CREATE TABLE operations(
 op_id TEXT PRIMARY KEY NOT NULL, actor TEXT NOT NULL, body_hash BLOB NOT NULL,
 state TEXT NOT NULL, outcome_ref TEXT);
CREATE TABLE changes(
 seq INTEGER PRIMARY KEY AUTOINCREMENT, topic TEXT NOT NULL,
 entity_id TEXT NOT NULL, revision INTEGER NOT NULL, scope_epoch INTEGER NOT NULL);
CREATE VIEW readable AS
 SELECT a.*,s.state AS source_state FROM assets AS a JOIN sources AS s ON a.source_id=s.id
 WHERE s.state='active' AND a.state='available' AND a.hidden=0;
CREATE TABLE migrations(version INTEGER PRIMARY KEY, script TEXT NOT NULL);
