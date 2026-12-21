-- Local data-only validation programs. The trusted interpreter lives in the app.
CREATE TABLE validators(
 id TEXT PRIMARY KEY,publisher TEXT NOT NULL,version INTEGER NOT NULL,
 document TEXT NOT NULL,digest BLOB NOT NULL,enabled INTEGER NOT NULL,
 failures INTEGER NOT NULL,generation INTEGER NOT NULL);
CREATE TABLE validator_events(
 seq INTEGER PRIMARY KEY AUTOINCREMENT,operation TEXT UNIQUE NOT NULL,
 digest BLOB NOT NULL,id TEXT NOT NULL,action TEXT NOT NULL);
CREATE TABLE validator_checks(
 operation TEXT PRIMARY KEY,id TEXT NOT NULL,generation INTEGER NOT NULL,status TEXT NOT NULL);
