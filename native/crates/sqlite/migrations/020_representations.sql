-- A revision of the primary file and a revision of its assembly are distinct.
-- Historical snapshots never authorize reads. Live projections join readable.
CREATE TABLE file_history(
 asset_id TEXT NOT NULL REFERENCES assets(id),revision INTEGER NOT NULL,
 object_key TEXT NOT NULL,evidence BLOB NOT NULL,state TEXT NOT NULL,
 bytes INTEGER,content BLOB,PRIMARY KEY(asset_id,revision));
INSERT INTO file_history
 SELECT a.id,a.revision,a.object_key,a.evidence,a.state,d.bytes,NULL
 FROM assets a LEFT JOIN discovered d ON d.asset_id=a.id AND d.stamp=a.evidence;
CREATE TRIGGER file_created AFTER INSERT ON assets BEGIN
 INSERT INTO file_history VALUES(new.id,new.revision,new.object_key,new.evidence,new.state,NULL,NULL);
END;
CREATE TRIGGER file_revised AFTER UPDATE OF revision ON assets WHEN new.revision!=old.revision BEGIN
 INSERT INTO file_history VALUES(new.id,new.revision,new.object_key,new.evidence,new.state,
 (SELECT bytes FROM discovered WHERE asset_id=new.id AND stamp=new.evidence LIMIT 1),NULL);
END;
CREATE TRIGGER measured AFTER INSERT ON discovered WHEN new.asset_id IS NOT NULL BEGIN
 UPDATE file_history SET bytes=new.bytes WHERE asset_id=new.asset_id AND
 revision=(SELECT revision FROM assets WHERE id=new.asset_id) AND evidence=new.stamp;
END;
CREATE TRIGGER remeasured AFTER UPDATE ON discovered WHEN new.asset_id IS NOT NULL AND
 (old.stamp!=new.stamp OR old.asset_id IS NOT new.asset_id) BEGIN
 UPDATE file_history SET bytes=new.bytes WHERE asset_id=new.asset_id AND
 revision=(SELECT revision FROM assets WHERE id=new.asset_id) AND evidence=new.stamp;
END;
CREATE TABLE exchange(
 asset_id TEXT NOT NULL, revision INTEGER NOT NULL, parser INTEGER NOT NULL, format TEXT NOT NULL,
 version TEXT NOT NULL, status TEXT NOT NULL, unit TEXT NOT NULL, basis TEXT NOT NULL,
 x_mm INTEGER,y_mm INTEGER,z_mm INTEGER,triangles INTEGER,instances INTEGER,slots INTEGER,
 width INTEGER,height INTEGER,depth INTEGER,alpha INTEGER,space TEXT NOT NULL,
 renderer TEXT NOT NULL, cache_key BLOB NOT NULL, PRIMARY KEY(asset_id,revision),
 FOREIGN KEY(asset_id,revision) REFERENCES file_history(asset_id,revision));
CREATE TABLE exchange_links(
 asset_id TEXT NOT NULL,revision INTEGER NOT NULL,position INTEGER NOT NULL,
 role TEXT NOT NULL,path TEXT NOT NULL,stamp BLOB,digest BLOB,bytes INTEGER,
 PRIMARY KEY(asset_id,revision,position),
 FOREIGN KEY(asset_id,revision) REFERENCES exchange(asset_id,revision) ON DELETE CASCADE);
CREATE INDEX exchange_dependencies ON exchange_links(path);
CREATE TABLE exchange_parts(
 asset_id TEXT NOT NULL,revision INTEGER NOT NULL,position INTEGER NOT NULL,
 role TEXT NOT NULL,label TEXT NOT NULL,PRIMARY KEY(asset_id,revision,position),
 FOREIGN KEY(asset_id,revision) REFERENCES exchange(asset_id,revision) ON DELETE CASCADE);
CREATE VIEW representations AS
 SELECT a.id AS asset_id,a.source_id,a.revision,a.evidence,a.object_key,a.kind,'ue' AS format,
 p.engine AS version,p.parser,p.status FROM readable a JOIN packages p ON a.id=p.asset_id AND
 p.revision=a.revision AND p.evidence=a.evidence
 UNION ALL SELECT a.id,a.source_id,a.revision,a.evidence,a.object_key,a.kind,r.format,r.version,r.parser,r.status
 FROM readable a JOIN exchange r ON r.asset_id=a.id AND r.revision=a.revision;
CREATE VIEW representation_links AS
 SELECT p.asset_id,p.revision,CASE WHEN e.soft THEN 'soft' ELSE 'hard' END AS role,e.path,NULL AS stamp
 FROM representations p JOIN package_edges e ON p.asset_id=e.asset_id WHERE p.format='ue'
 UNION ALL SELECT p.asset_id,p.revision,e.role,e.path,e.stamp
 FROM representations p JOIN exchange_links e USING(asset_id,revision)
 WHERE NOT EXISTS(SELECT 1 FROM pack_limits l WHERE l.source_id=p.source_id AND substr(e.path,1,length(l.path))=l.path);
