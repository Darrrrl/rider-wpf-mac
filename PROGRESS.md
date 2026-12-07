# Progress log

## Environment (recorded 2026-12-07)

| What | Version |
| --- | --- |
| macOS | 27.0 (26A428), Darwin 27.0.0 |
| Chip | Apple M4 Pro (arm64) |
| .NET SDK | 10.0.401 (also 9.0.305); runtimes 8.0.28, 9.0.9, 10.0.12 |
| JDK | Amazon Corretto 21.0.7 (used for the plugin build); OpenJDK 24 is the system default |
| Rider | 2025.2.2 (build 252.26199.154) at `/Applications/Rider.app` |
| Xcode CLT | `/Applications/Xcode.app` |
| LibreWPF.Sdk | 0.1.0-preview.69 (latest on NuGet.org on this date; the upstream README already mentions .70, which is not published) |

Nothing had to be installed. Gradle comes from the wrapper in `plugin/`.

## Log

### 2026-12-07
- M0: recorded environment.
- M0: skeleton for `samples/`, `host/`, `xaml-edit/`, `plugin/` and `check.sh`. `./check.sh` passes on a clean copy of the tracked files. **M0 done.**
