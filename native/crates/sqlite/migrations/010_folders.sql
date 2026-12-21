CREATE TABLE folders(
 source_id TEXT NOT NULL REFERENCES sources(id), path TEXT NOT NULL,
 last_seen TEXT NOT NULL REFERENCES scans(op), PRIMARY KEY(source_id,path));
CREATE INDEX folder_files ON assets(source_id,object_key,kind) WHERE hidden=0 AND state='available';
