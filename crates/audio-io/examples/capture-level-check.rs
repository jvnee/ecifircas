//! Read-only loopback level checks. Never records samples or changes routing.
use std::{
    collections::VecDeque,
    time::{Duration, Instant},
};
fn main() -> Result<(), String> {
    for rate in [48000, 44100, 88200, 96000] {
        let mut capture = audio_io::loopback::Loopback::start_converted(None, rate)?;
        let source = capture.source_format();
        let mut queue = VecDeque::new();
        let until = Instant::now() + Duration::from_secs(3);
        let (mut count, mut peak, mut squares) = (0_u64, 0.0_f64, 0.0_f64);
        while Instant::now() < until {
            capture.drain(&mut queue)?;
            for frame in queue.drain(..) {
                for value in frame {
                    count += 1;
                    peak = peak.max(value.abs());
                    squares += value * value;
                }
            }
            std::thread::sleep(Duration::from_millis(2));
        }
        println!(
            "CAPTURE_LEVEL rate={rate} source_rate={} samples={count} peak={peak:.6} rms={:.6}",
            source.0,
            (squares / count.max(1) as f64).sqrt()
        );
    }
    Ok(())
}
