# AGENTS.md

## What this repository is

Design/specification repo for a vacancy-monitoring system (空室状態監視システム) built on TWELITE + MONOSTICK + Azure. **No implementation code exists yet** — it currently holds only Japanese design documents. There is no build, test, lint, or CI to run; don't go looking for them.

## Documentation (in `docs/`, all Japanese)

Read in order; `詳細設計書.md` is the source of truth for implementation.

| File | Contents |
| --- | --- |
| `docs/要件定義書.md` | Requirements: FR / NFR / HW, acceptance criteria (T-01…) |
| `docs/WebUI仕様書.md` | Screens, colors, display items, polling behavior |
| `docs/詳細設計書.md` | TWELITE packet format, Cosmos DB schema, REST API, gateway/Functions/WebUI design, planned stack |

Filenames are Japanese — English searches (`requirements`, `spec`, `design`) will not match.

## Non-obvious domain facts

- Vacancy logic is easy to invert: the reed switch (NO, wired DI1–GND) **closes when the key is present**, pulling DI1 Low = 使用中 (occupied). Key removed → DI1 High = 空室 (vacant). See `詳細設計書.md` §4.1.2.
- State-change detection happens **in the ingest API** (compares against `current_state`), not in the gateway — the gateway forwards every packet verbatim.

## Conventions

- Keep documentation in Japanese; record design decisions in the docs, not only in chat.
- Branch naming: `docs/<topic>` (e.g. `docs/requirements-definition`, `docs/detailed-design`), merged to `main` via PR.
- Remote: `github.com/nicerice21/check-vacancy-status`.
