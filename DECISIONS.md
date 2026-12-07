# Decisions

| Date | Question | Choice | Why |
| --- | --- | --- | --- |
| 2026-12-07 | Which IntelliJ Platform SDK does the plugin compile against? | The installed Rider 2025.2.2 via `local(riderPath)`, overridable with `-PriderPath` | Avoids a multi-GB download; matches the Rider the user actually runs. Reversible by switching to `rider("2025.2.2")`. |
| 2026-12-07 | Gradle / Kotlin / IntelliJ Platform Gradle Plugin versions | Gradle 9.7.1 (wrapper), Kotlin 2.2.0, IPGP 2.20.1 | Gradle 9.7.1 was already cached; Kotlin 2.2 matches what platform 252 bundles; IPGP is the latest release. |
| 2026-12-07 | JDK for the plugin | Corretto 21 (toolchain 21) | Platform 252 requires Java 21. |
| 2026-12-07 | .NET target for host and xaml-edit | net10.0, SDK pinned in `global.json` (10.0.401, latestFeature) | LibreWPF requires `net10.0-windows`; the host must share that runtime. |
