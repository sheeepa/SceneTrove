CREATE TABLE mesh_references(
 asset_id TEXT NOT NULL REFERENCES packages(asset_id),path TEXT NOT NULL,
 PRIMARY KEY(asset_id,path));
ALTER TABLE corrections ADD COLUMN form TEXT CHECK(form IN ('whole','part','group','unknown'));
