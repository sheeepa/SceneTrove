-- Manual membership is evidence, not a destructive merge. Every action has an additive inverse.
CREATE TABLE relation_actions(
 seq INTEGER PRIMARY KEY REFERENCES register_ops(seq),root TEXT NOT NULL REFERENCES assets(id),
 root_rev INTEGER NOT NULL,peer TEXT NOT NULL REFERENCES assets(id),peer_rev INTEGER NOT NULL,
 action TEXT NOT NULL,undone INTEGER REFERENCES relation_actions(seq));
CREATE INDEX recent_relations ON relation_actions(root,seq DESC);
CREATE TABLE work_events(
 seq INTEGER NOT NULL REFERENCES relation_actions(seq),asset_id TEXT NOT NULL REFERENCES assets(id),
 revision INTEGER NOT NULL,work TEXT NOT NULL,role TEXT NOT NULL,preferred INTEGER NOT NULL,
 PRIMARY KEY(seq,asset_id));
CREATE INDEX work_versions ON work_events(asset_id,revision,seq DESC);
CREATE INDEX work_groups ON work_events(work,seq DESC);
CREATE VIEW linked_items AS
 SELECT r.*,w.work,w.role,w.preferred FROM readable r JOIN work_events w
 ON w.asset_id=r.id AND w.revision=r.revision WHERE w.work!='' AND w.seq=(
    SELECT max(k.seq) FROM work_events k WHERE k.asset_id=r.id AND k.revision=r.revision);
CREATE TABLE declines(
 seq INTEGER PRIMARY KEY REFERENCES relation_actions(seq),a TEXT NOT NULL,b TEXT NOT NULL,
 a_rev INTEGER NOT NULL,b_rev INTEGER NOT NULL,declined INTEGER NOT NULL);
CREATE INDEX decline_pairs ON declines(a,b,a_rev,b_rev,seq DESC);
CREATE INDEX reverse_ue ON package_edges(path COLLATE NOCASE);
CREATE INDEX historical_content ON file_history(content) WHERE content IS NOT NULL;
