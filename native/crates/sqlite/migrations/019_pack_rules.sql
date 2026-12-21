-- Only the current rule head applies. Old snapshots remain available for explicit undo.
CREATE TABLE pack_policy(source_id TEXT PRIMARY KEY REFERENCES sources(id),head TEXT NOT NULL,watch INTEGER NOT NULL);
INSERT INTO pack_policy SELECT source_id,'',0 FROM links;
CREATE TABLE pack_edits(
 op TEXT PRIMARY KEY,source_id TEXT NOT NULL REFERENCES sources(id),previous TEXT NOT NULL,
 request BLOB NOT NULL,before_count INTEGER,after_count INTEGER,affected INTEGER,plans INTEGER,recheck INTEGER);
CREATE TABLE pack_rules(
 op TEXT NOT NULL REFERENCES pack_edits(op),action TEXT NOT NULL,path TEXT NOT NULL,value TEXT NOT NULL,
 anchor BLOB NOT NULL,peer BLOB NOT NULL,PRIMARY KEY(op,action,path));
CREATE VIEW pack_limits AS SELECT p.source_id,r.action,r.path FROM pack_rules r
 JOIN pack_policy p ON p.head=r.op WHERE r.action IN ('pause','exclude');
CREATE TABLE pack_relocations(source_id TEXT NOT NULL REFERENCES sources(id),file_key TEXT NOT NULL,
 asset_id TEXT NOT NULL REFERENCES assets(id),PRIMARY KEY(source_id,file_key));
CREATE INDEX available_stamp ON assets(source_id,evidence) WHERE state='available';
ALTER TABLE albums ADD COLUMN category TEXT NOT NULL DEFAULT '';
ALTER TABLE albums ADD COLUMN collapsed INTEGER NOT NULL DEFAULT 0;
ALTER TABLE albums ADD COLUMN paused INTEGER NOT NULL DEFAULT 0;
