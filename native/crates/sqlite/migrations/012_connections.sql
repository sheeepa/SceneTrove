CREATE TABLE link_events(
 op TEXT PRIMARY KEY,source_id TEXT NOT NULL REFERENCES sources(id),
 expected_rev INTEGER NOT NULL,new_state TEXT NOT NULL);
