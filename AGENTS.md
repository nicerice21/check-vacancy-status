# AGENTS.md

## What this repository is

Repository for a vacancy-monitoring system (空室状態監視システム) built on TWELITE + MONOSTICK + Azure. It holds the Japanese design documents plus a scaffold of the implementation:

| Directory    | Stack                          | State                                                              |
| ------------ | ------------------------------ | ------------------------------------------------------------------ |
| `gateway/`   | .NET 10 / C# worker service    | Serial receiver (MONOSTICK auto-detect), ingest client, retry/buffer, system tray app (Windows service optional), file log; unit-tested |
| `functions/` | Azure Functions (Python 3.12)  | ingest/state/history/telemetry/export を実装（Cosmos DB 永続化）    |
| `web/`       | Static HTML/CSS/JS, Chart.js   | Status polling + admin dashboard（API 接続先は `js/config.js`）     |

- Build/test: `dotnet test VacancyMonitor.sln` (gateway tests).
- Functions tests: `python -m pytest functions/tests -q`.
- Functions syntax check: `python -m compileall -q functions`.
- CI: `.github/workflows/ci.yml`.
- Release: push a `v*` or `gateway-v*` tag; `.github/workflows/release-gateway.yml` builds the gateway and publishes a GitHub Release.

## Documentation (in `docs/`, all Japanese)

Read in order; `詳細設計書.md` is the source of truth for implementation.

| File                  | Contents                                                                                         |
| --------------------- | ------------------------------------------------------------------------------------------------ |
| `docs/要件定義書.md`  | Requirements: FR / NFR / HW, acceptance criteria (T-01…)                                         |
| `docs/WebUI仕様書.md` | Screens, colors, display items, polling behavior                                                 |
| `docs/詳細設計書.md`  | TWELITE packet format, Cosmos DB schema, REST API, gateway/Functions/WebUI design, planned stack |

Filenames are Japanese — English searches (`requirements`, `spec`, `design`) will not match.

## Non-obvious domain facts

- Vacancy logic is **inverted relative to the reed switch**: the reed switch (NO, wired DI1–GND) **closes when the magnet approaches**, pulling DI1 Low = 空室 (vacant) — the key is on its hook. Key removed → DI1 High = 使用中 (occupied). The raw signal is exposed as `IsReedSwitchOn`; the state mapping lives in `TwelitePacket.State`. See `詳細設計書.md` §4.1.2.
- State-change detection happens **in the ingest API** (compares against `current_state`), not in the gateway — the gateway forwards every packet verbatim.
- The MONOSTICK must run **App_Wings** (parent app). With another app installed it emits packets as `0x01` (arbitrary data), which the gateway rejects; the design expects `0x81`.
- Real hardware verified: FTDI "USB Serial Port" (COM9 on this machine), child LID `0x78` (unconfigured default), ~3059 mV, LRC8 checksum matching `詳細設計書.md` §4.1.

## Conventions

- Please create a branch with an appropriate unit of work, implement the features, and then submit a pull request.
- Please keep the scope of changes in the pull request easy to understand.
- Regarding version control, make sure to commit at appropriate intervals.
- Please build appropriate tests. CI/CD will be run using GitHub Actions.
- Ensure that document consistency is maintained before and after implementation.
- Remote: `github.com/nicerice21/check-vacancy-status`.
- Please refer to reliable sources.

## Reliable sources (list the manufacturer's website)

- https://twelite.net/
  - https://twelite.net/data-sheets/twelite-dip/blue-red/latest.html
