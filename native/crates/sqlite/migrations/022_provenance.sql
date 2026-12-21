-- Rights are annotations only. They cannot enable training, publication, IO or execution.
CREATE TABLE register_ops(
 seq INTEGER PRIMARY KEY AUTOINCREMENT,operation TEXT NOT NULL UNIQUE,digest BLOB NOT NULL);
CREATE TABLE provenance(
 seq INTEGER PRIMARY KEY REFERENCES register_ops(seq),
 owner TEXT NOT NULL,pack INTEGER NOT NULL, withdrawn INTEGER NOT NULL,creator TEXT NOT NULL,
 site TEXT NOT NULL,received TEXT NOT NULL,license TEXT NOT NULL,proof TEXT NOT NULL,
 reviewer TEXT NOT NULL,reviewed INTEGER NOT NULL,uses TEXT NOT NULL);
CREATE INDEX rights_revisions ON provenance(owner,pack,seq DESC);
CREATE TABLE provenance_scope(
 seq INTEGER NOT NULL REFERENCES provenance(seq),asset_id TEXT NOT NULL REFERENCES assets(id),
 evidence BLOB NOT NULL,revision INTEGER NOT NULL, PRIMARY KEY(seq,asset_id));
CREATE INDEX rights_member ON provenance_scope(asset_id,seq);
CREATE TABLE decision_history(
 seq INTEGER PRIMARY KEY AUTOINCREMENT,scene_id TEXT NOT NULL,plan_revision INTEGER NOT NULL,
 entry_id TEXT NOT NULL,asset_id TEXT NOT NULL,revision INTEGER,chosen INTEGER NOT NULL,ordinal INTEGER NOT NULL);
INSERT INTO decision_history(scene_id,plan_revision,entry_id,asset_id,revision,chosen,ordinal)
 SELECT e.scene_id,s.revision,e.entry_id,e.asset_id,
 CASE WHEN a.evidence=e.reviewed_evidence THEN a.revision ELSE NULL END,e.chosen,e.ordinal
 FROM entries e JOIN assets a ON a.id=e.asset_id JOIN scenes s ON s.id=e.scene_id;
CREATE TRIGGER record_choice AFTER INSERT ON entries BEGIN
 INSERT INTO decision_history(scene_id,plan_revision,entry_id,asset_id,revision,chosen,ordinal)
 SELECT new.scene_id,s.revision,new.entry_id,new.asset_id,
 CASE WHEN a.evidence=new.reviewed_evidence THEN a.revision ELSE NULL END,new.chosen,new.ordinal
 FROM scenes s JOIN assets a ON a.id=new.asset_id WHERE s.id=new.scene_id;
END;
CREATE INDEX decision_versions ON decision_history(scene_id,entry_id,seq DESC);
