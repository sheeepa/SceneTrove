ALTER TABLE scenes ADD COLUMN project_file INTEGER NOT NULL DEFAULT 0 CHECK (project_file IN (0,1));
