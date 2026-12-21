CREATE TABLE index_history(
 epoch INTEGER PRIMARY KEY CHECK(epoch>0),
 seal BLOB NOT NULL CHECK(length(seal)=32),
 config INTEGER NOT NULL CHECK(config>0),
 scope INTEGER NOT NULL CHECK(scope>=0),
 catalog INTEGER NOT NULL CHECK(catalog>=0));
