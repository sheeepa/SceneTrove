-- Independent copy runs. No engine ticket or source deletion is stored here.
CREATE TABLE workshop_runs(
 id TEXT PRIMARY KEY,ticket TEXT UNIQUE NOT NULL,label TEXT NOT NULL,request TEXT NOT NULL,plan BLOB NOT NULL,
 processor INTEGER NOT NULL,stage BLOB NOT NULL,seal BLOB NOT NULL,phase TEXT NOT NULL,
 created INTEGER NOT NULL,touched INTEGER NOT NULL,step INTEGER NOT NULL);
CREATE TABLE workshop_artifacts(
 job TEXT NOT NULL REFERENCES workshop_runs(id),ordinal INTEGER NOT NULL,
 role TEXT NOT NULL,name TEXT NOT NULL,original TEXT NOT NULL,pick INTEGER NOT NULL,
 source_digest BLOB NOT NULL,digest BLOB NOT NULL,bytes INTEGER NOT NULL,needs TEXT NOT NULL,note TEXT NOT NULL,
 evidence BLOB, PRIMARY KEY(job,ordinal),UNIQUE(job,name));
CREATE TABLE workshop_journal(
 job TEXT NOT NULL REFERENCES workshop_runs(id),step INTEGER NOT NULL,phase TEXT NOT NULL,
 at INTEGER NOT NULL,ordinal INTEGER,evidence BLOB, PRIMARY KEY(job,step));
