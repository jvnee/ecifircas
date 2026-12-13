//! Optional AVRCP channel. Rejection or malformed control data cannot stop audio.
use bt_hci::avrcp::{Action, Target};
use bt_l2cap::{Channel, Frame};
use std::collections::VecDeque;

pub const CID: u16 = 0x46;

pub struct Controls {
    channel: Channel,
    target: Target,
    outgoing: VecDeque<Vec<u8>>,
    deadline: u64,
    open: bool,
    failed: bool,
}

impl Controls {
    pub fn new(now_ms: u64) -> Result<Self, String> {
        let mut channel = Channel::new(0x17, CID, 512, 112).map_err(error)?;
        let first = channel.connect().map_err(error)?;
        Ok(Self {
            channel,
            target: Target::default(),
            outgoing: VecDeque::from([first]),
            deadline: now_ms.saturating_add(10_000),
            open: false,
            failed: false,
        })
    }
    pub fn poll(&mut self, now_ms: u64) {
        if !self.open && now_ms >= self.deadline {
            self.disable();
        }
    }
    pub fn disable(&mut self) {
        if !self.failed {
            println!("ECIFIRCAS_MEDIA_CONTROLS unavailable");
        }
        self.failed = true;
        self.outgoing.clear();
    }
    pub fn take_outgoing(&mut self) -> Option<Vec<u8>> {
        self.outgoing.pop_front()
    }
    pub fn put_back(&mut self, packet: Vec<u8>) {
        self.outgoing.push_front(packet);
    }
    fn queue(&mut self, packet: Vec<u8>) -> Result<(), String> {
        if self.outgoing.len() >= 8 || packet.len() > 516 {
            return Err("Media control queue limit reached".into());
        }
        self.outgoing.push_back(packet);
        Ok(())
    }
    pub fn receive(&mut self, packet: &[u8], now_ms: u64) -> Result<Option<Action>, String> {
        let frame = Frame::parse(packet).map_err(error)?;
        if self.failed {
            return Ok(None);
        }
        if frame.cid == 1 {
            for reply in self
                .channel
                .on_additional_signalling(packet)
                .map_err(error)?
            {
                self.queue(reply)?;
            }
            if self.channel.is_open() && !self.open {
                self.open = true;
                println!("ECIFIRCAS_MEDIA_CONTROLS ready");
            } else if self.open && self.channel.is_disconnected() {
                self.disable();
            }
            return Ok(None);
        }
        if frame.cid != CID {
            return Ok(None);
        }
        let bytes = self.channel.receive(packet).map_err(error)?;
        let update = match self.target.receive(bytes, now_ms) {
            Ok(update) => update,
            Err(_) => return Ok(None), // Ignore invalid input; no system action.
        };
        if let Some(reply) = update.response {
            self.queue(self.channel.send(&reply).map_err(error)?)?;
        }
        Ok(update.action)
    }
}

fn error(value: impl std::fmt::Debug) -> String {
    format!("AVRCP media controls: {value:?}")
}

#[cfg(windows)]
pub fn dispatch(action: Action) {
    use windows_sys::Win32::UI::Input::KeyboardAndMouse::{
        INPUT, INPUT_0, INPUT_KEYBOARD, KEYBDINPUT, KEYEVENTF_KEYUP, SendInput,
        VK_MEDIA_NEXT_TRACK, VK_MEDIA_PLAY_PAUSE, VK_MEDIA_PREV_TRACK, VK_MEDIA_STOP,
    };
    let key = match action {
        Action::PlayPause => VK_MEDIA_PLAY_PAUSE,
        Action::Stop => VK_MEDIA_STOP,
        Action::Next => VK_MEDIA_NEXT_TRACK,
        Action::Previous => VK_MEDIA_PREV_TRACK,
    };
    let make = |flags| INPUT {
        r#type: INPUT_KEYBOARD,
        Anonymous: INPUT_0 {
            ki: KEYBDINPUT {
                wVk: key,
                wScan: 0,
                dwFlags: flags,
                time: 0,
                dwExtraInfo: 0,
            },
        },
    };
    let inputs = [make(0), make(KEYEVENTF_KEYUP)];
    // Only fixed media keys can reach this API. No peer-supplied virtual key,
    // window handle, command text, or keyboard shortcut is accepted.
    let sent = unsafe { SendInput(2, inputs.as_ptr(), std::mem::size_of::<INPUT>() as i32) };
    println!("ECIFIRCAS_MEDIA_ACTION {action:?} delivered={}", sent == 2);
}
