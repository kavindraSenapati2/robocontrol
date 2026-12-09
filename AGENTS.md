# Working Rules (RoboControl)

Follow these rules in every session:

1. **The owner is not technical.** Report in plain language, explaining technical terms in brackets the first time they appear. Keep reports short.
2. **One milestone at a time.** Use one branch per milestone (`b1-protocol`, `b2-serial-simulator`, etc.) and small commits with clear messages.
3. **Run everything yourself.** Build and run tests before claiming "done". Show real pass counts. Clearly state what requires manual/hardware verification.
4. **Git.** Never commit `bin/`, `obj/`, user secrets, or local test dumps.
5. **Tools and versions.** Never assume package versions or APIs from memory. Check installed `.NET` SDKs (`dotnet --list-sdks`) and inspect added NuGet package APIs.
6. **Keep logic separate from screens.** Everything testable without opening a window lives in `RoboControl.Core` (with zero WPF references). No business logic in code-behind.
7. **Honesty.** Never claim hardware integration tests passed unless run on real hardware. Without a physical arm, document simulator-based testing honestly.
8. **Safety.** Put "Learning project, not for diagnosis / Not for safety-critical or clinical use" in README and app UI. Document hardware power warnings prominently in `docs/WIRING.md`.
9. **PROGRESS.md.** Keep milestone status, run commands, test commands, and known issues updated at every milestone.
10. **Code quality.** Small files, clear names, invariant-culture formatting for CSV/protocol numbers, friendly error messages (never raw crashes).
