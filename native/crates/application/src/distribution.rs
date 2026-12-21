use shijing_domain::{Error, Result};
pub trait Installation {
    fn stage(&mut self) -> Result<usize>;
    fn migrate(&mut self) -> Result<()>;
    fn recheck(&self, count: usize) -> Result<()>;
    fn activate(&mut self) -> Result<()>;
}
pub fn install(slot: &mut impl Installation) -> Result<usize> {
    let count = slot.stage()?;
    if count == 0 {
        return Err(Error::Blocked);
    }
    slot.migrate()?;
    slot.recheck(count)?;
    slot.activate()?;
    Ok(count)
}
pub trait Retirement {
    fn inspect(&mut self) -> Result<usize>;
    fn start(&mut self) -> Result<()>;
    fn keep(&mut self, index: usize) -> Result<()>;
    fn finish(&mut self) -> Result<()>;
}
pub fn retire(slot: &mut impl Retirement, confirmed: bool) -> Result<usize> {
    if !confirmed {
        return Err(Error::CapabilityDenied);
    }
    let count = slot.inspect()?;
    if count == 0 {
        return Err(Error::Blocked);
    }
    slot.start()?;
    for i in 0..count {
        slot.keep(i)?
    }
    slot.finish()?;
    Ok(count)
}
#[cfg(test)]
mod tests {
    use super::*;
    struct Steps(Vec<usize>);
    impl Installation for Steps {
        fn stage(&mut self) -> Result<usize> {
            self.0.push(1);
            Ok(2)
        }
        fn migrate(&mut self) -> Result<()> {
            self.0.push(2);
            Ok(())
        }
        fn recheck(&self, _: usize) -> Result<()> {
            Err(Error::RevisionConflict)
        }
        fn activate(&mut self) -> Result<()> {
            panic!("published damaged copy")
        }
    }
    impl Retirement for Steps {
        fn inspect(&mut self) -> Result<usize> {
            Ok(3)
        }
        fn start(&mut self) -> Result<()> {
            self.0.push(3);
            Ok(())
        }
        fn keep(&mut self, index: usize) -> Result<()> {
            self.0.push(index);
            if index == 1 { Err(Error::Busy) } else { Ok(()) }
        }
        fn finish(&mut self) -> Result<()> {
            panic!("completed partial removal")
        }
    }
    #[test]
    fn no_activation_on_changed_image_and_no_unconfirmed_retirement() {
        let mut slot = Steps(vec![]);
        assert_eq!(retire(&mut slot, false), Err(Error::CapabilityDenied));
        assert_eq!(install(&mut slot), Err(Error::RevisionConflict));
        assert_eq!(retire(&mut slot, true), Err(Error::Busy));
        assert_eq!(slot.0, [1, 2, 3, 0, 1]);
    }
}
