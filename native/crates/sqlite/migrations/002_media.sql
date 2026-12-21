ALTER TABLE assets ADD COLUMN form TEXT NOT NULL DEFAULT 'unknown';
ALTER TABLE assets ADD COLUMN components INTEGER CHECK(components>0);
CREATE TABLE media(
 asset_id TEXT PRIMARY KEY REFERENCES assets(id), revision INTEGER NOT NULL,
 evidence BLOB NOT NULL, png BLOB NOT NULL CHECK(length(png) BETWEEN 1 AND 8388608),
 origin TEXT NOT NULL, generator INTEGER NOT NULL);
DROP VIEW readable;
CREATE VIEW readable AS
 SELECT a.*,s.state AS source_state FROM assets AS a JOIN sources AS s ON a.source_id=s.id
 WHERE s.state='active' AND a.state='available' AND a.hidden=0;
