# Level completion binary format

Level numbers start at 1. Bit index 0 represents level 1. Levels beyond the decoded range are incomplete. The encoder omits trailing incomplete levels. An empty map encodes as the single byte `10`.

All byte examples are hexadecimal. The format is binary. Adjust stores the bytes as a Base64 string in `SharedPrefs`.

## Header

The high nibble of the first byte identifies the version. The low nibble depends on the version.

| Header | Meaning |
| --- | --- |
| `10`–`1F` | Version 1. The low nibble gives the number of consecutive completed levels at the start. |
| `20` | Version 2. The payload lists completed levels below the last completed level. |
| `21` | Version 2. The payload lists incomplete levels below the last completed level. |

Any other header is invalid or identifies an unsupported version. A missing header is invalid.

## Version 1

The initial run represents 0–15 completed levels. After the header, read blocks until the end of the record. Each block starts with one byte. Its high two bits give the type and its low six bits give the number of levels in the block, from 1 to 63. Blocks describe consecutive levels immediately after the initial run.

| Type bits | Meaning | Payload |
| --- | --- | --- |
| `00` | All levels are incomplete | None |
| `01` | All levels are complete | None |
| `10` | Bit mask | `ceil(length / 8)` bytes. Offset 0 is the least significant bit of the first byte. A set bit means complete. Ignore padding bits. |
| `11` | Completed offsets | One byte for the number of offsets, followed by that many one-byte offsets. Offsets start at 0, increase strictly, and are smaller than the block length. The remaining levels are incomplete. |

A zero-length block or a truncated payload is invalid. If the header is `10` and blocks follow it, the first level must be incomplete.

`11 02 42` describes one completed level, two incomplete levels, and two more completed levels. `10 01 41` describes only level 2 as completed.

## Version 2

The payload starts with the number of the last completed level. This level is implicitly complete in both modes. The rest of the payload is a sequence of positive differences between listed level numbers. The previous level starts at 0. Read differences until the end of the record. Each accumulated level number must be strictly below the last completed level.

With header `20`, levels below the last completed level start as incomplete and each listed level is marked complete. With header `21`, those levels start as complete and each listed level is marked incomplete. Either list may be empty.

The last completed level and every difference use the shortest unsigned LEB128 representation of a positive 32-bit signed integer (`1`–`2,147,483,647`). Each byte holds seven data bits, least significant group first. The high bit is set when another byte follows. Zero, overlong encodings, values above the maximum, and truncated integers are invalid.

| Bytes | Decoded map |
| --- | --- |
| `20 E8 07` | Only level 1000 is complete. |
| `20 E8 07 81 01 AB 01` | Levels 129, 300, and 1000 are complete. |
| `21 E8 07 11 1F` | Levels 1–1000 are complete except levels 17 and 48. |
| `21 4F` | Levels 1–79 are all complete. |

## Format selection

The encoder compares the total binary sizes of version 1 and both version 2 modes, including headers. Version 1 uses the smallest block representation and wins ties with version 2. If the two version 2 modes tie and are smaller than version 1, the completed-level list wins. The decoder accepts both versions regardless of which representation the encoder would select today.
