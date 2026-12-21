CREATE TABLE file_runs(id TEXT PRIMARY KEY,op TEXT UNIQUE NOT NULL,body_hash BLOB NOT NULL,
 state TEXT NOT NULL CHECK(state IN ('accepted','committed','undone')));
