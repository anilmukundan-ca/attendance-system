# AttendanceApp.Import — Phase 2 Reserved

This folder is a stub placeholder for the **Biometric CSV Import** feature
planned for Phase 2.

## Phase 2 Overview

Phase 2 will add two components:

1. **BiometricCsvCleaner** — an offline utility that reads the raw punch-clock
   CSV, removes artifacts, validates rows, and produces a clean validated CSV.

2. **BiometricImportService** — reads the cleaned CSV and upserts
   `attendance_day` rows with `input_source = 'BIOMETRIC'`.

## Phase 1 Compatibility Notes

The Phase 1 DB schema is forward-compatible:
- `attendance_day.input_source` column accepts `'MANUAL'` or `'BIOMETRIC'`.
- `employees.biometric_id` is a nullable unique column ready for mapping.
- The Biometric CSV Import menu item is visible but disabled (greyed out)
  in Phase 1 with tooltip: *"Available in Phase 2"*.

**Do not implement any logic here in Phase 1.**
