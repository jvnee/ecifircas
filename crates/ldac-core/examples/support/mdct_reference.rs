//! Pre-optimization analysis path, retained only for equivalence and performance checks.
use std::f64::consts::{FRAC_PI_2, PI};

use crate::Rate;

pub struct Analysis {
    previous: Vec<f64>,
    basis: Vec<f64>,
}

impl Analysis {
    pub fn new(rate: Rate) -> Self {
        let samples = usize::from(rate.samples_per_channel());
        let size = samples as f64;
        let mut basis = Vec::with_capacity(2 * samples * samples);
        for bin in 0..samples {
            for sample in 0..2 * samples {
                let phase = PI / size * (sample as f64 + 0.5);
                let window = (phase * 0.5).sin().powi(2);
                let cosine = ((phase + FRAC_PI_2) * (bin as f64 + 0.5)).cos();
                basis.push(window * cosine * (2.0 / size));
            }
        }
        Self {
            previous: vec![0.0; samples],
            basis,
        }
    }

    pub fn transform(&mut self, pcm: &[f64], spectrum: &mut [f64]) -> Result<(), ()> {
        let samples = self.previous.len();
        if pcm.len() != samples || spectrum.len() != samples || pcm.iter().any(|s| !s.is_finite()) {
            return Err(());
        }
        for (coefficient, weights) in spectrum
            .iter_mut()
            .zip(self.basis.chunks_exact(2 * samples))
        {
            *coefficient = self
                .previous
                .iter()
                .chain(pcm)
                .zip(weights)
                .map(|(s, w)| s * w)
                .sum();
        }
        self.previous.copy_from_slice(pcm);
        Ok(())
    }
}
