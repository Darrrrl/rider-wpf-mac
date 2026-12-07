# rider-wpf-mac: instructions for the agent

You are building a Rider plugin that gives WPF development on macOS a run button and a Visual Studio-like designer. You work alone in a long unattended session. **Read `PLAN.md` first and do it in order.** Nobody is available to answer questions.

## Rules
1. `PLAN.md` holds the milestones, `PROGRESS.md` is your log. At session start read both and continue at the first unchecked task. Tick a task only when its check passes.
2. Decide, don't ask. Take the simplest reversible option and log it in `DECISIONS.md` (date, question, choice, why).
3. Done means a green check. Never weaken or delete a test. Anything only a human can judge goes into `docs/playtest-checklist.md`, not into a ticked box.
4. Commit small and often to `main`. `./check.sh` (build and all tests) passes at every milestone.
5. Network: NuGet, Gradle/Maven, JetBrains repositories, GitHub (read-only for other projects), official installers for the .NET SDK and JDK. Stay inside this repo; read no personal files.
6. **This needs macOS on Apple Silicon.** If you are not on it, say so at the top of `PROGRESS.md` and do only the tasks that are testable elsewhere; never claim macOS behaviour you did not run.
7. Reuse before writing: LibreWPF for WPF itself, OpenDevelop's designer and its out-of-process protocol (MIT) if M1 shows it works, Rider's own XAML editing and debugger. Keep license notices for anything copied.
8. Verify versions and APIs against the actual sources; LibreWPF is a preview and changes often. Pin exact versions.
9. XAML edits must be minimal text diffs: untouched lines, comments, whitespace and attribute order stay byte-identical.
10. Fixes to LibreWPF itself go into `patches/` with a repro, not into a vendored copy. Do not open issues or pull requests on other people's repos.
