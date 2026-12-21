#[derive(PartialEq, Eq, Debug, Clone, Copy)]
pub enum Eligibility {
    Ready,
    OutsideScope,
    MissingComponent,
    Stale,
}
pub fn eligible(visible: bool, current: bool, component: bool) -> Eligibility {
    if !visible {
        Eligibility::OutsideScope
    } else if !current {
        Eligibility::Stale
    } else if !component {
        Eligibility::MissingComponent
    } else {
        Eligibility::Ready
    }
}
#[derive(Clone, Copy)]
pub enum Action {
    Pause,
    Resume,
    Cancel,
    Retry,
}
impl Action {
    pub fn transition(self, state: &str, eligibility: Eligibility) -> Option<&'static str> {
        if eligibility != Eligibility::Ready {
            return None;
        }
        match (self, state) {
            (Self::Retry, "failed") | (Self::Resume, "paused") => Some("queued"),
            (Self::Pause, "queued" | "running") => Some("paused"),
            (Self::Cancel, "queued" | "running" | "paused") => Some("cancelled"),
            _ => None,
        }
    }
}
