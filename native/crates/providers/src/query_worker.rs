//! Bound CPU requests independently of worker startup, without timing out a different window's reply.
use shijing_application::encoding::{Batch, Budget, EmbeddingProvider, QueryEncoder, Task};
use shijing_domain::{Error, Result, retrieval::Space};
use std::{
    sync::{
        Arc,
        atomic::{AtomicBool, Ordering},
        mpsc::{self, RecvTimeoutError, SyncSender},
    },
    time::{Duration, Instant},
};

struct Request {
    space: Space,
    task: Task,
    texts: Vec<String>,
    images: Vec<Vec<u8>>,
    deadline: Instant,
    cancelled: Arc<AtomicBool>,
    reply: SyncSender<Result<Vec<Vec<f32>>>>,
}
pub struct QueryWorker {
    input: SyncSender<Request>,
    vision: SyncSender<Request>,
}

struct Active(Arc<AtomicBool>);
impl Drop for Active {
    fn drop(&mut self) {
        self.0.store(true, Ordering::Release);
    }
}

impl QueryWorker {
    pub fn new(encoder: Arc<dyn EmbeddingProvider>) -> Self {
        Self {
            input: Self::queue(encoder.clone(), 8),
            vision: Self::queue(encoder, 1),
        }
    }
    fn queue(encoder: Arc<dyn EmbeddingProvider>, capacity: usize) -> SyncSender<Request> {
        let (input, queue) = mpsc::sync_channel::<Request>(capacity);
        std::thread::spawn(move || {
            while let Ok(job) = queue.recv() {
                if job.cancelled.load(Ordering::Acquire) || Instant::now() >= job.deadline {
                    continue;
                }
                let result = encoder
                    .encode(
                        &job.space,
                        Batch {
                            task: job.task,
                            texts: &job.texts,
                            images: &job.images,
                        },
                    )
                    .and_then(|rows| {
                        if rows.len() == job.texts.len().max(job.images.len()) {
                            Ok(rows)
                        } else {
                            Err(Error::Blocked)
                        }
                    });
                if !job.cancelled.load(Ordering::Acquire) {
                    let _ = job.reply.send(result);
                }
            }
        });
        input
    }
}
impl QueryEncoder for QueryWorker {
    fn request(
        &self,
        space: &Space,
        batch: Batch<'_>,
        budget: &Budget<'_>,
    ) -> Result<Vec<Vec<f32>>> {
        let vision = matches!(batch.task, Task::Pictures | Task::Combined);
        if !(1..=8).contains(&batch.texts.len().max(batch.images.len()))
            || (vision && batch.images.len() != 1)
        {
            return Err(Error::InvalidInput);
        }
        let until = Instant::now()
            + Duration::from_millis(budget.check()?.min(if vision { 60_000 } else { 4500 }));
        let (reply, result) = mpsc::sync_channel(1);
        let active = Active(Arc::new(AtomicBool::new(false)));
        let queue = if vision { &self.vision } else { &self.input };
        queue
            .try_send(Request {
                space: space.clone(),
                task: batch.task,
                texts: batch.texts.to_owned(),
                images: batch.images.to_owned(),
                deadline: until,
                cancelled: active.0.clone(),
                reply,
            })
            .map_err(|_| Error::Busy)?;
        loop {
            budget.check()?;
            let budget_left = until
                .checked_duration_since(Instant::now())
                .ok_or(Error::ProviderUnavailable)?;
            match result.recv_timeout(budget_left.min(Duration::from_millis(15))) {
                Ok(value) => {
                    budget.check()?;
                    return value;
                }
                Err(RecvTimeoutError::Timeout) => (),
                Err(RecvTimeoutError::Disconnected) => return Err(Error::ProviderUnavailable),
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use shijing_application::encoding::Device;
    use std::sync::{Mutex, mpsc::Receiver};
    struct Slow(Mutex<Receiver<f32>>);
    impl EmbeddingProvider for Slow {
        fn build(&self, _: &Space, _: Batch<'_>, _: Device) -> Result<Vec<Vec<f32>>> {
            Err(Error::Blocked)
        }
        fn unload(&self) {}
        fn space(&self, _: &str) -> Result<Space> {
            Ok(Space {
                model: "m".into(),
                revision: "1".into(),
                weights: [1; 32],
                protocol: [2; 32],
                dimension: 1,
                storage: "f32".into(),
                backend: "test".into(),
                metric: "cosine".into(),
                normalized: true,
            })
        }
        fn encode(&self, _: &Space, b: Batch<'_>) -> Result<Vec<Vec<f32>>> {
            let value = if b.texts[0] == "late" {
                self.0
                    .lock()
                    .unwrap()
                    .recv_timeout(Duration::from_secs(3))
                    .unwrap()
            } else {
                0.75
            };
            Ok(vec![vec![value]])
        }
    }
    #[test]
    fn cancellation_does_not_put_late_values_into_the_next_response() {
        let (send, recv) = mpsc::channel();
        let encoder = Arc::new(Slow(Mutex::new(recv)));
        let space = encoder.space("m").unwrap();
        let worker = QueryWorker::new(encoder);
        let pre = Budget {
            deadline_ms: 2000,
            now: &|| 0,
            cancelled: &|| true,
        };
        assert_eq!(
            worker.encode(&space, "cancelled", &pre),
            Err(Error::ListExpired)
        );
        let deadline = Budget {
            deadline_ms: 35,
            now: &|| 0,
            cancelled: &|| false,
        };
        let outcome = worker.encode(&space, "late", &deadline);
        assert_eq!(outcome, Err(Error::ProviderUnavailable));
        send.send(0.25).unwrap();
        let current = Budget {
            deadline_ms: 2000,
            now: &|| 0,
            cancelled: &|| false,
        };
        assert_eq!(worker.encode(&space, "fresh", &current).unwrap(), [0.75]);
    }
}
