use audio_io::equalizer::{Band, Preset, Processor, Shared};
use std::{
    alloc::{GlobalAlloc, Layout, System},
    cell::Cell,
};

struct CountingAllocator;
thread_local! {static TRACK:Cell<bool>=const{Cell::new(false)};static ALLOCATIONS:Cell<usize>=const{Cell::new(0)};}
fn count() {
    let _ = TRACK.try_with(|active| {
        if active.get() {
            let _ = ALLOCATIONS.try_with(|n| n.set(n.get() + 1));
        }
    });
}
// SAFETY: allocation and deallocation are forwarded unchanged to System.
unsafe impl GlobalAlloc for CountingAllocator {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        count();
        unsafe { System.alloc(layout) }
    }
    unsafe fn alloc_zeroed(&self, layout: Layout) -> *mut u8 {
        count();
        unsafe { System.alloc_zeroed(layout) }
    }
    unsafe fn realloc(&self, ptr: *mut u8, layout: Layout, new: usize) -> *mut u8 {
        count();
        unsafe { System.realloc(ptr, layout, new) }
    }
    unsafe fn dealloc(&self, ptr: *mut u8, layout: Layout) {
        unsafe { System.dealloc(ptr, layout) }
    }
}
#[global_allocator]
static ALLOCATOR: CountingAllocator = CountingAllocator;

#[test]
fn processing_retargeting_and_atomic_reads_allocate_nothing() {
    let shared = Shared::default();
    let mut preset = Preset {
        enabled: true,
        preamp: -12.0,
        count: 20,
        ..Preset::default()
    };
    for (i, band) in preset.bands.iter_mut().enumerate() {
        *band = Band {
            kind: (i % 5) as u8,
            enabled: true,
            hz: 30.0 * 1.35_f64.powi(i as i32),
            gain: 1.0,
            q: 0.707,
        };
    }
    assert!(shared.publish(9, preset));
    let mut processor = Processor::new(48000).unwrap();
    TRACK.with(|flag| flag.set(true));
    for frame in 0..48000 {
        if frame % 128 == 0 {
            if let Some((_, _, preset)) = shared.snapshot() {
                processor.request(preset);
            }
            processor.advance_pending();
        }
        let out = processor.process([0.1, -0.1]);
        std::hint::black_box(out);
    }
    TRACK.with(|flag| flag.set(false));
    let allocations = ALLOCATIONS.with(Cell::get);
    assert_eq!(allocations, 0);
}

#[test]
fn interrupted_fades_are_continuous_and_bypass_returns_to_unity() {
    let mut processor = Processor::new(48000).unwrap();
    let mut cut = Preset {
        enabled: true,
        preamp: -12.0,
        ..Preset::default()
    };
    assert!(processor.request(cut));
    let mut previous = 0.2_f64;
    let mut largest = 0_f64;
    for i in 0..10000 {
        if i % 80 == 0 {
            cut.preamp = if i % 160 == 0 { -12.0 } else { -3.0 };
            processor.request(cut);
        }
        processor.advance_pending();
        let sample = processor.process([0.2, 0.2])[0];
        largest = largest.max((sample - previous).abs());
        previous = sample;
    }
    assert!(largest < 0.002, "abrupt transition: {largest}");
    processor.request(Preset::default());
    for _ in 0..5000 {
        processor.advance_pending();
        processor.process([0.2, 0.2]);
    }
    assert!((processor.process([0.2, 0.2])[0] - 0.2).abs() < 1e-12);
}
