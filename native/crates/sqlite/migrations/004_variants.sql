CREATE TABLE variants(id INTEGER PRIMARY KEY, png BLOB NOT NULL CHECK(length(png) BETWEEN 1 AND 8388608));
CREATE TABLE thumbnails(asset_id TEXT PRIMARY KEY REFERENCES assets(id), revision INTEGER NOT NULL,
    evidence BLOB NOT NULL, variant_id INTEGER NOT NULL REFERENCES variants(id));
DROP VIEW readable;
CREATE VIEW readable AS
 SELECT a.*,s.state AS source_state,
  CASE WHEN NOT EXISTS(SELECT 1 FROM media WHERE asset_id=a.id) THEN t.variant_id END AS variant
 FROM assets a JOIN sources s ON a.source_id=s.id
 LEFT JOIN thumbnails t ON a.id=t.asset_id AND a.evidence=t.evidence AND a.revision=t.revision
 WHERE s.state='active' AND a.state='available' AND a.hidden=0;
