CREATE TABLE derivations(
 asset_id TEXT PRIMARY KEY REFERENCES assets(id),revision INTEGER NOT NULL,evidence BLOB NOT NULL,
 generator INTEGER NOT NULL,reason TEXT NOT NULL,png_digest BLOB);
