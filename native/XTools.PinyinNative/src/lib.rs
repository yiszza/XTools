//! C ABI shim exposing per-character pinyin readings from `ib-pinyin`.
//!
//! The C# side uses these readings to build its search index. Only pinyin
//! data/querying is used from ib-pinyin; no matching algorithm is reimplemented.
//!
//! Output format for one UTF-16 code unit:
//!   reading1<US>reading2<US>...<US>readingN
//! Records are separated by U+001E (RS). A surrogate pair is emitted as two
//! raw records so the C# index keeps one record per UTF-16 code unit.

use std::slice;
use std::sync::OnceLock;
use ib_pinyin::pinyin::{PinyinData, PinyinNotation};

const RECORD_SEPARATOR: u16 = 0x1e;
const UNIT_SEPARATOR: u16 = 0x1f;

static DATA: OnceLock<PinyinData> = OnceLock::new();

fn data() -> &'static PinyinData {
    DATA.get_or_init(|| PinyinData::new(PinyinNotation::Ascii | PinyinNotation::AsciiFirstLetter))
}

/// Returns the native shim data version.
#[no_mangle]
pub extern "C" fn ib_pinyin_readings_version() -> u32 {
    1
}

/// Writes per-code-unit readings as UTF-16 with RS/US separators.
///
/// Returns the number of UTF-16 units written, or 0 when the output buffer is
/// too small. Callers should retry with a larger buffer.
#[no_mangle]
pub extern "C" fn ib_pinyin_readings_utf16(
    input: *const u16,
    len: usize,
    out: *mut u16,
    cap: usize,
) -> usize {
    if input.is_null() || out.is_null() {
        return 0;
    }

    let units = unsafe { slice::from_raw_parts(input, len) };
    let out_slice = unsafe { slice::from_raw_parts_mut(out, cap) };
    let mut written = 0usize;
    let mut overflow = false;

    macro_rules! push_unit {
        ($u:expr) => {
            if written < cap {
                out_slice[written] = $u;
                written += 1;
            } else {
                overflow = true;
            }
        };
    }

    // Small stack-allocated deduplication buffer for ASCII pinyin readings of one code unit.
    // Most Chinese characters have 1–4 short ASCII readings (<= 6 bytes each), avoiding heap
    // allocation on every character while still handling arbitrary counts cleanly.
    const MAX_STACK_BYTES: usize = 128;
    const MAX_STACK_READINGS: usize = 16;
    let mut stack_buf = [0u8; MAX_STACK_BYTES];
    let mut stack_offsets = [0u8; MAX_STACK_READINGS + 1];
    let mut heap_readings: Vec<String> = Vec::new();

    let mut i = 0;
    while i < len {
        if i > 0 {
            push_unit!(RECORD_SEPARATOR);
        }

        let unit = units[i];

        // Keep surrogate pairs aligned with the C# string: emit the two raw
        // UTF-16 units as separate records instead of treating them as one char.
        if (0xD800..=0xDBFF).contains(&unit)
            && i + 1 < len
            && (0xDC00..=0xDFFF).contains(&units[i + 1])
        {
            push_unit!(unit);
            push_unit!(RECORD_SEPARATOR);
            push_unit!(units[i + 1]);
            i += 2;
            continue;
        }

        let scalar = char::from_u32(unit as u32);
        let mut reading_count = 0usize;
        let mut stack_count = 0usize;
        let mut stack_used = 0usize;
        let mut used_heap = false;
        heap_readings.clear();

        if let Some(c) = scalar {
            data().get_pinyins_and_for_each(c, |py| {
                let Some(ascii) = py.notation(PinyinNotation::Ascii) else {
                    return;
                };
                let bytes = ascii.as_bytes();

                // Check duplicates in stack buffer first.
                for idx in 0..stack_count {
                    let start = stack_offsets[idx] as usize;
                    let end = stack_offsets[idx + 1] as usize;
                    if &stack_buf[start..end] == bytes {
                        return;
                    }
                }
                if used_heap && heap_readings.iter().any(|existing| existing == ascii) {
                    return;
                }

                if reading_count > 0 {
                    push_unit!(UNIT_SEPARATOR);
                }
                for b in bytes {
                    push_unit!(*b as u16);
                }

                if !used_heap
                    && stack_count < MAX_STACK_READINGS
                    && stack_used + bytes.len() <= MAX_STACK_BYTES
                {
                    stack_buf[stack_used..stack_used + bytes.len()].copy_from_slice(bytes);
                    stack_used += bytes.len();
                    stack_count += 1;
                    stack_offsets[stack_count] = stack_used as u8;
                } else {
                    used_heap = true;
                    heap_readings.push(ascii.to_string());
                }
                reading_count += 1;
            });
        }

        if reading_count == 0 {
            push_unit!(unit);
        }

        if overflow {
            return 0;
        }

        i += 1;
    }

    if overflow {
        0
    } else {
        written
    }
}
