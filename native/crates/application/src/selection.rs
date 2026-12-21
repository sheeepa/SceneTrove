use shijing_domain::{
    AssetId, Error, Result,
    selection::{Board, Checked, Command, decide},
};

#[derive(Debug, PartialEq, Eq, Clone)]
pub struct Receipt {
    pub revision: u64,
    pub sequence: u64,
    pub approved: Vec<AssetId>,
}
pub struct Operation {
    pub id: String,
    pub actor: String,
    pub digest: [u8; 32],
}
pub trait SelectionStore: Send + Sync {
    fn board(&self) -> Result<Board>;
    fn operation(&self, id: &str, actor: &str, hash: Option<&[u8; 32]>) -> Result<Option<Receipt>>;
    fn commit(&self, cmd: Checked, op: &Operation) -> Result<Receipt>;
}
pub struct Selection {
    store: std::sync::Arc<dyn SelectionStore>,
    digest: fn(&[u8]) -> Result<[u8; 32]>,
}
impl Selection {
    pub fn new(
        store: std::sync::Arc<dyn SelectionStore>,
        digest: fn(&[u8]) -> Result<[u8; 32]>,
    ) -> Self {
        Self { store, digest }
    }
    pub fn board(&self) -> Result<Board> {
        self.store.board()
    }
    pub fn lookup(&self, id: &str) -> Result<Receipt> {
        self.store
            .operation(id, "desktop", None)?
            .ok_or(Error::NotVisible)
    }
    pub fn change(&self, id: &str, cmd: &Command) -> Result<Receipt> {
        let op = Operation {
            id: id.into(),
            actor: "desktop".into(),
            digest: (self.digest)(&canonical(cmd))?,
        };
        if let Some(r) = self.store.operation(id, &op.actor, Some(&op.digest))? {
            return Ok(r);
        }
        let checked = decide(&self.store.board()?, cmd);
        match checked.and_then(|c| self.store.commit(c, &op)) {
            Err(Error::RevisionConflict) => self
                .store
                .operation(id, &op.actor, Some(&op.digest))?
                .ok_or(Error::RevisionConflict),
            other => other,
        }
    }
    pub fn approved(&self, scene: &str, rev: u64) -> Result<Vec<AssetId>> {
        self.board()?
            .scenes
            .into_iter()
            .find(|s| s.id == scene)
            .ok_or(Error::NotVisible)?
            .approved(rev)
    }
}

fn canonical(cmd: &Command) -> Vec<u8> {
    use shijing_domain::selection::Edit;
    fn field(out: &mut Vec<u8>, s: &str) {
        out.extend((s.len() as u64).to_le_bytes());
        out.extend(s.as_bytes());
    }
    let mut out = b"desk/v1".to_vec();
    out.extend(cmd.expected.to_le_bytes());
    match &cmd.edit {
        Edit::Apply {
            scope,
            catalog,
            batch,
        } => {
            use shijing_domain::selection::{Batch, Shelf};
            out.push(8);
            out.extend(scope.to_le_bytes());
            out.extend(catalog.to_le_bytes());
            match batch {
                Batch::Members {
                    shelf,
                    insert,
                    members,
                } => {
                    out.push(match shelf {
                        Shelf::Basket => 0,
                        Shelf::Favorites => 1,
                    });
                    out.push(u8::from(*insert));
                    for item in members {
                        field(&mut out, &item.asset.0);
                        out.extend((item.position as u64).to_le_bytes());
                    }
                }
                Batch::Annotations(rows) => {
                    out.push(2);
                    for row in rows {
                        field(&mut out, &row.asset.0);
                        for value in [&row.note, &row.form] {
                            out.push(u8::from(value.is_some()));
                            if let Some(s) = value {
                                field(&mut out, s);
                            }
                        }
                    }
                }
            }
        }
        Edit::Basket(ids) => {
            out.push(1);
            for id in ids {
                field(&mut out, &id.0);
            }
        }
        Edit::Favorite(id, on) => {
            out.push(2);
            field(&mut out, &id.0);
            out.push(u8::from(*on));
        }
        Edit::Correct(id, note, form) => {
            out.push(if form.is_some() { 6 } else { 3 });
            if let Some(f) = form {
                field(&mut out, f);
            }
            field(&mut out, &id.0);
            if let Some(s) = note {
                field(&mut out, s)
            }
        }
        Edit::SaveFile {
            scene,
            entry,
            asset,
            revision,
        } => {
            out.push(7);
            field(&mut out, scene);
            field(&mut out, entry);
            field(&mut out, &asset.0);
            out.extend(revision.to_le_bytes());
        }
        Edit::Save(s) => {
            out.push(4);
            field(&mut out, &s.id);
            field(&mut out, &s.title);
            field(&mut out, &s.note);
            for e in &s.entries {
                field(&mut out, &e.id);
                field(&mut out, e.asset.as_ref().map_or("", |a| a.0.as_str()));
                out.push(u8::from(e.chosen));
                field(&mut out, &e.note);
            }
        }
        Edit::Choose(id, changes) => {
            out.push(5);
            field(&mut out, id);
            for (entry, on) in changes {
                field(&mut out, entry);
                out.push(u8::from(*on));
            }
        }
    }
    out
}
