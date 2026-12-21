CREATE TABLE workshop_recipes(
 id TEXT NOT NULL,revision INTEGER NOT NULL CHECK(revision>0),document TEXT NOT NULL,
 operation TEXT NOT NULL UNIQUE,created INTEGER NOT NULL,PRIMARY KEY(id,revision));
