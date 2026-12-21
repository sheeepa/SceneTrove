//! Five-minute, revocable references for one authenticated Core instance.
//! Only vectors and permission facts live in the book. No filenames or image bytes are retained.
use crate::{
    encoding::{Batch, Budget, Task},
    indexer::{Generation, Resources},
    matrix::Input,
    media::Pixels,
    semantic::Lookup,
};
use shijing_domain::{
    AssetId, Error, Result, Revision,
    binding::{Digest, Lane, Role},
    judgment::{ImageGrant, ImageOrigin},
    retrieval::Space,
};
use std::{
    collections::VecDeque,
    sync::{Arc, Mutex},
};

#[derive(Clone, Copy, Debug)]
pub struct Capabilities {
    pub shared: bool,
    pub native: bool,
    pub near: f32,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Mode {
    Similar,
    Dual,
    Neighbors,
    Split,
    Combined,
}
impl Mode {
    pub fn modified(self) -> bool {
        matches!(self, Self::Combined | Self::Split)
    }
    fn check(self, g: &Generation, text: &str) -> Result<()> {
        if text.len() > 512
            || (if self.modified() {
                text.trim().is_empty()
            } else {
                !text.is_empty()
            })
        {
            return Err(Error::InvalidInput);
        }
        let picture = lane(g, Role::Pictures)?;
        let documents = lane(g, Role::Documents)?;
        if (matches!(self, Self::Combined | Self::Dual)
            && (!g.pictures.shared || !picture.shares_query(documents)))
            || (self == Self::Combined && !g.pictures.native)
        {
            return Err(Error::ProviderUnavailable);
        }
        if self == Self::Neighbors {
            lane(g, Role::VisualNeighbors)?;
        }
        Ok(())
    }
}
pub enum Source<'a> {
    Library(AssetId, Revision),
    External(&'a [u8]),
}
pub struct Request<'a> {
    pub mode: Mode,
    pub source: Source<'a>,
    pub modifier: &'a str,
    pub instance: &'a str,
}
pub struct Entry {
    pub grant: Arc<ImageGrant>,
    pub mode: Mode,
    pub phrase: Digest,
    pub vector: Vec<f32>,
    pub visual: Option<Vec<f32>>,
    pub reused: bool,
    pub encoded: usize,
}
impl Entry {
    pub fn first<'a>(&self, g: &'a Generation) -> Result<&'a Space> {
        let first = if self.mode == Mode::Split {
            Role::Documents
        } else {
            Role::Pictures
        };
        Ok(&lane(g, first)?.space)
    }
    pub fn inputs<'a>(
        &'a self,
        g: &'a Generation,
        q: &'a Lookup<'_>,
        mut text: Vec<Input<'a>>,
    ) -> Result<Vec<Input<'a>>> {
        let pictures = lane(g, Role::Pictures)?;
        if self.mode == Mode::Split {
            if text.len() != 2 {
                return Err(Error::ProviderUnavailable);
            }
            text.sort_by_key(|input| input.role == Role::Pictures);
            text.push(Input {
                role: Role::Pictures,
                space: &pictures.space,
                vector: &self.vector,
            });
            return Ok(text);
        }
        if self.vector != q.input || !pictures.space.permits(q.space) {
            return Err(Error::Blocked);
        }
        let mut inputs = vec![Input {
            role: Role::Pictures,
            space: &pictures.space,
            vector: q.input,
        }];
        match self.mode {
            Mode::Dual | Mode::Combined => inputs.push(Input {
                role: Role::Documents,
                space: &lane(g, Role::Documents)?.space,
                vector: q.input,
            }),
            Mode::Neighbors => inputs.push(Input {
                role: Role::VisualNeighbors,
                space: &lane(g, Role::VisualNeighbors)?.space,
                vector: self.visual.as_deref().ok_or(Error::Blocked)?,
            }),
            Mode::Similar => (),
            Mode::Split => return Err(Error::Blocked),
        }
        Ok(inputs)
    }
}
fn lane(g: &Generation, role: Role) -> Result<&Lane> {
    g.manifest
        .lanes
        .iter()
        .find(|l| l.role == role)
        .ok_or(Error::ProviderUnavailable)
}

#[derive(Default)]
pub struct Book(Mutex<VecDeque<Arc<Entry>>>);
impl Book {
    pub fn clear(&self) {
        if let Ok(mut book) = self.0.lock() {
            book.clear();
        }
    }
    pub fn keep(&self, entry: Entry, now: u64) -> Result<Arc<Entry>> {
        let mut book = self.0.lock().map_err(|_| Error::Busy)?;
        book.retain(|v| v.grant.expires_ms > now);
        if entry.grant.token == [0; 32]
            || entry.grant.expires_ms <= now
            || book.iter().any(|v| v.grant.token == entry.grant.token)
        {
            return Err(Error::Blocked);
        }
        let entry = Arc::new(entry);
        book.push_front(entry.clone());
        book.truncate(8);
        Ok(entry)
    }
    pub fn find(&self, token: Digest, g: &Generation, now: u64) -> Result<Arc<Entry>> {
        let mut book = self.0.lock().map_err(|_| Error::Busy)?;
        book.retain(|v| v.grant.expires_ms > now);
        book.iter()
            .find(|v| {
                let s = &v.grant;
                s.token == token
                    && (s.catalog, s.index, s.scope)
                        == (g.manifest.catalog, g.epoch, g.manifest.scope)
            })
            .cloned()
            .ok_or(Error::ListExpired)
    }
    pub fn remove(&self, token: Digest) -> Result<bool> {
        let mut book = self.0.lock().map_err(|_| Error::Busy)?;
        let len = book.len();
        book.retain(|v| v.grant.token != token);
        Ok(book.len() != len)
    }
}

fn resize(source: Pixels) -> Result<Pixels> {
    let Pixels { width, height, rgb } = source;
    if width == 0
        || height == 0
        || width > 2048
        || height > 2048
        || (width * height) as usize != rgb.len()
    {
        return Err(Error::InvalidInput);
    }
    if width.max(height) <= 1024 {
        return Ok(Pixels { width, height, rgb });
    }
    let mut pixels = Vec::with_capacity((width.div_ceil(2) * height.div_ceil(2)) as usize);
    for y in (0..height).step_by(2) {
        for x in (0..width).step_by(2) {
            let mut sum = [0u32; 3];
            let mut count = 0;
            for row in y..height.min(y + 2) {
                for col in x..width.min(x + 2) {
                    for (s, v) in sum.iter_mut().zip(rgb[(row * width + col) as usize]) {
                        *s += u32::from(v);
                    }
                    count += 1;
                }
            }
            pixels.push(sum.map(|v| ((v + count / 2) / count) as u8));
        }
    }
    Ok(Pixels {
        width: width.div_ceil(2),
        height: height.div_ceil(2),
        rgb: pixels,
    })
}

pub fn current(r: &Resources, g: &Generation, origin: &ImageOrigin) -> Result<()> {
    if let ImageOrigin::Library(id, rev) = origin {
        let hash = g.images.get(id).ok_or(Error::NotVisible)?;
        r.media.check_reference(id, rev.0, hash)?;
    }
    Ok(())
}

pub fn prepare(
    r: &Resources,
    g: &Generation,
    request: Request<'_>,
    budget: &Budget<'_>,
) -> Result<Entry> {
    budget.check()?;
    let Request {
        mode,
        modifier,
        source,
        instance,
    } = request;
    mode.check(g, modifier)?;
    if instance.is_empty() {
        return Err(Error::CapabilityDenied);
    }
    let picture = lane(g, Role::Pictures)?;
    let (origin, png) = match source {
        Source::Library(id, rev) => {
            let origin = ImageOrigin::Library(id.clone(), rev);
            current(r, g, &origin)?;
            let png = (mode == Mode::Combined)
                .then(|| r.media.thumbnail(&id, rev.0))
                .transpose()?;
            (origin, png)
        }
        Source::External(bytes) => {
            let p = resize(r.media.decode_external(bytes)?)?;
            let png = (r.png)(p.width, p.height, &p.rgb).ok_or(Error::InvalidInput)?;
            (ImageOrigin::External, Some(png))
        }
    };
    let mut encoded = 0;
    let mut compute = |space: &Space, joint: bool| -> Result<Vec<f32>> {
        budget.check()?;
        let texts = if joint {
            vec![modifier.to_owned()]
        } else {
            vec![]
        };
        let images = std::slice::from_ref(png.as_ref().ok_or(Error::NotVisible)?);
        let mut rows = r.queries.request(
            space,
            Batch {
                task: if joint {
                    Task::Combined
                } else {
                    Task::Pictures
                },
                texts: &texts,
                images,
            },
            budget,
        )?;
        if rows.len() != 1
            || rows[0].len() != space.dimension
            || rows[0].iter().any(|n| !n.is_finite())
            || (rows[0].iter().map(|v| v * v).sum::<f32>() - 1.).abs() > 0.002
        {
            return Err(Error::Blocked);
        }
        encoded += 1;
        Ok(rows.remove(0))
    };
    let mut read = |l: &Lane| match &origin {
        ImageOrigin::Library(id, rev) => g
            .matrix
            .vector(id, *rev, l.role)
            .map(|v| v.to_vec())
            .ok_or(Error::NotVisible),
        ImageOrigin::External => compute(&l.space, false),
    };
    let original = read(picture)?;
    let visual = (mode == Mode::Neighbors)
        .then(|| read(lane(g, Role::VisualNeighbors)?))
        .transpose()?;
    let mut duplicate_group = g
        .matrix
        .similar(&picture.space, &original, g.pictures.near)?
        .into_iter()
        .collect::<std::collections::HashSet<_>>();
    if let ImageOrigin::Library(id, _) = &origin {
        let digest = g.images.get(id).ok_or(Error::NotVisible)?;
        duplicate_group.extend(
            g.images
                .iter()
                .filter(|(_, d)| *d == digest)
                .map(|(k, _)| k.clone()),
        );
    }
    let vector = if mode == Mode::Combined {
        compute(&picture.space, true)?
    } else {
        original
    };
    budget.check()?;
    current(r, g, &origin)?;
    let reused = matches!(origin, ImageOrigin::Library(..));
    let grant = Arc::new(ImageGrant {
        origin,
        token: (r.issue)()?,
        instance: instance.into(),
        scope: g.manifest.scope,
        catalog: g.manifest.catalog,
        index: g.epoch,
        expires_ms: ((budget.now)() / 1000 * 1000).saturating_add(300_000),
        duplicate_group,
    });
    Ok(Entry {
        grant,
        mode,
        vector,
        visual,
        phrase: (r.fingerprint)(modifier.as_bytes())?,
        reused,
        encoded,
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    fn sample(key: u8) -> Entry {
        Entry {
            grant: Arc::new(ImageGrant {
                token: [key; 32],
                origin: ImageOrigin::External,
                instance: "test".into(),
                index: 1,
                scope: 1,
                catalog: 1,
                expires_ms: 1000,
                duplicate_group: Default::default(),
            }),
            reused: false,
            mode: Mode::Similar,
            encoded: 1,
            vector: vec![0., 1.],
            phrase: [0; 32],
            visual: None,
        }
    }
    #[test]
    fn references_are_bounded_revocable_and_expire() {
        let book = Book::default();
        assert!(book.keep(sample(0), 1).is_err());
        assert!(book.keep(sample(1), 1000).is_err());
        book.keep(sample(1), 12).unwrap();
        assert!(book.keep(sample(1), 14).is_err());
        for i in 2..=9 {
            book.keep(sample(i), 16).unwrap();
        }
        assert!(!book.remove([1; 32]).unwrap());
        assert!(book.remove([2; 32]).unwrap());
        assert!(!book.remove([2; 32]).unwrap());
        let mut next = sample(11);
        Arc::get_mut(&mut next.grant).unwrap().expires_ms = 2000;
        book.keep(next, 1000).unwrap();
        assert!(!book.remove([8; 32]).unwrap());
        assert_eq!(book.0.lock().unwrap().len(), 1);
        book.clear();
        assert!(!book.remove([11; 32]).unwrap());
    }
    #[test]
    fn external_resize_checks_dimensions_and_does_not_stretch_odd_images() {
        let pixels = |width, height, n| Pixels {
            width,
            height,
            rgb: vec![[21, 100, 254]; n],
        };
        assert!(resize(pixels(1, 1, 0)).is_err());
        assert!(resize(pixels(0, 5, 0)).is_err());
        assert!(resize(pixels(2049, 1, 2049)).is_err());
        let out = resize(pixels(1025, 3, 3075)).unwrap();
        assert_eq!((out.width, out.height), (513, 2));
        assert_eq!(out.rgb, vec![[21, 100, 254]; 1026]);
    }
}
