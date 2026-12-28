# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Added `CsvReader`, `CsvRow`, `CsvWriter`, `CsvOptions` and `CsvFormatException`: an RFC 4180 CSV reader and writer with spans over reused buffers, no allocation per row, typed access with `ISpanParsable<T>`, size limits and optional formula escaping.
- Initial project structure from the factory utility template.
