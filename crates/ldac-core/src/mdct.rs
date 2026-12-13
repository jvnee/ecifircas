//! Lapped analysis transform for a single PCM channel.

use std::f64::consts::PI;
use std::sync::{Arc, OnceLock};

use crate::Rate;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Error {
    BlockSize,
    NonFinitePcm,
}

/// One channel of MDCT analysis state with a half-frame overlap.
///
/// The first call uses zero history. Feed a final block of zeros to emit the
/// trailing overlap. Use a separate instance for each channel.
pub struct Analysis {
    previous: Vec<f64>,
    scratch: Vec<Complex>,
    plan: Arc<Plan>,
}

#[derive(Clone, Copy, Default)]
struct Complex {
    re: f64,
    im: f64,
}

impl Complex {
    fn phase(angle: f64) -> Self {
        let (im, re) = angle.sin_cos();
        Self { re, im }
    }

    fn product(self, other: Self) -> Self {
        Self {
            re: self.re * other.re - self.im * other.im,
            im: self.re * other.im + self.im * other.re,
        }
    }
}

struct Plan {
    window: Vec<f64>,
    pre: Vec<Complex>,
    post: Vec<Complex>,
    twiddles: Vec<Complex>,
    reversed: Vec<usize>,
}

impl Plan {
    fn new(samples: usize) -> Self {
        let size = samples as f64;
        let length = samples / 2;
        let bits = length.trailing_zeros();
        Self {
            window: (0..2 * samples)
                .map(|i| (PI / size * (i as f64 + 0.5) * 0.5).sin().powi(2))
                .collect(),
            pre: (0..length)
                .map(|i| Complex::phase(-PI * i as f64 / size))
                .collect(),
            post: (0..length)
                .map(|i| Complex::phase(-PI * (i as f64 + 0.25) / size))
                .collect(),
            twiddles: (0..length / 2)
                .map(|i| Complex::phase(-2.0 * PI * i as f64 / length as f64))
                .collect(),
            reversed: (0..length)
                .map(|i| i.reverse_bits() >> (usize::BITS - bits))
                .collect(),
        }
    }
}

impl Analysis {
    pub fn new(rate: Rate) -> Self {
        let samples = usize::from(rate.samples_per_channel());
        // The two bounded, immutable plans are shared across channels and reconnects.
        // Each channel owns its overlap and FFT scratch; transforms allocate nothing.
        static SMALL: OnceLock<Arc<Plan>> = OnceLock::new();
        static LARGE: OnceLock<Arc<Plan>> = OnceLock::new();
        let table = if samples == 128 { &SMALL } else { &LARGE };
        Self {
            previous: vec![0.0; samples],
            scratch: vec![Complex::default(); samples / 2],
            plan: Arc::clone(table.get_or_init(|| Arc::new(Plan::new(samples)))),
        }
    }

    /// Transform one hop of finite normalized PCM into frequency-ordered bins.
    /// Each slice has `Rate::samples_per_channel()` elements.
    pub fn transform(&mut self, pcm: &[f64], spectrum: &mut [f64]) -> Result<(), Error> {
        let samples = self.previous.len();
        if pcm.len() != samples || spectrum.len() != samples {
            return Err(Error::BlockSize);
        }
        if pcm.iter().any(|sample| !sample.is_finite()) {
            return Err(Error::NonFinitePcm);
        }
        // Fold the windowed 2N input into a DCT-IV. Pack its even and reversed
        // odd inputs into an N/2 complex FFT: each result supplies two real
        // coefficients. This preserves the original MDCT normalization.
        let windowed = |i: usize| {
            let value = if i < samples {
                self.previous[i]
            } else {
                pcm[i - samples]
            };
            value * self.plan.window[i]
        };
        let folded = |i: usize| {
            if i < samples / 2 {
                -windowed(3 * samples / 2 - 1 - i) - windowed(3 * samples / 2 + i)
            } else {
                windowed(i - samples / 2) - windowed(3 * samples / 2 - 1 - i)
            }
        };
        for i in 0..samples / 2 {
            let value = Complex {
                re: folded(2 * i),
                im: folded(samples - 1 - 2 * i),
            };
            self.scratch[self.plan.reversed[i]] = value.product(self.plan.pre[i]);
        }
        let length = self.scratch.len();
        let mut width = 2;
        while width <= length {
            let half = width / 2;
            let stride = length / width;
            for block in self.scratch.chunks_exact_mut(width) {
                let (first, second) = block.split_at_mut(half);
                for ((even, odd), &twiddle) in first
                    .iter_mut()
                    .zip(second)
                    .zip(self.plan.twiddles.iter().step_by(stride))
                {
                    let previous = *even;
                    let product = odd.product(twiddle);
                    *even = Complex {
                        re: previous.re + product.re,
                        im: previous.im + product.im,
                    };
                    *odd = Complex {
                        re: previous.re - product.re,
                        im: previous.im - product.im,
                    };
                }
            }
            width *= 2;
        }
        for i in 0..samples / 2 {
            let value = self.scratch[i].product(self.plan.post[i]);
            spectrum[2 * i] = value.re * (2.0 / samples as f64);
            spectrum[samples - 1 - 2 * i] = -value.im * (2.0 / samples as f64);
        }
        self.previous.copy_from_slice(pcm);
        Ok(())
    }
}
