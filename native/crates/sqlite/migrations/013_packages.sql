CREATE TABLE packages(
 asset_id TEXT PRIMARY KEY REFERENCES assets(id), revision INTEGER NOT NULL,evidence BLOB NOT NULL,
 parser INTEGER NOT NULL, engine TEXT NOT NULL, ue4 INTEGER NOT NULL, ue5 INTEGER NOT NULL, raw TEXT NOT NULL,
 names INTEGER NOT NULL, imports INTEGER NOT NULL, exports INTEGER NOT NULL, registrations INTEGER NOT NULL,
 registered TEXT NOT NULL, exported TEXT NOT NULL, components INTEGER NOT NULL, scripts INTEGER NOT NULL,
 status TEXT NOT NULL, candidate TEXT NOT NULL, mount TEXT NOT NULL);
CREATE INDEX package_candidate ON packages(candidate);
CREATE TABLE package_edges(
 asset_id TEXT NOT NULL REFERENCES packages(asset_id),soft INTEGER NOT NULL,path TEXT NOT NULL,
 PRIMARY KEY(asset_id,soft,path));
CREATE TABLE package_tags(
 asset_id TEXT NOT NULL REFERENCES packages(asset_id),name TEXT NOT NULL,value TEXT NOT NULL,
 PRIMARY KEY(asset_id,name));
