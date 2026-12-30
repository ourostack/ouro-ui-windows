# Working in ouro-ui-windows

- Trunk-based: `main` is the only long-lived branch. Small pull requests, auto-merge on, merged green within about 30 minutes.
- Commit as `16390116+arimendelow@users.noreply.github.com`. No AI attribution anywhere: no `Co-Authored-By` lines, no "Generated with" footers. The one exception is the exact credit line Copilot's cloud requires on commits made there: leave it as it is.
- What comes from core is vendored by release tag and SHA-256 and never edited. Change core, then bump the pin.
- Generated files are committed and checked in CI; never edit them by hand.
- CI runs only on free GitHub-hosted runners (`windows-latest`, `ubuntu-latest`).
- Builds and UI checks run on GitHub's `windows-latest`, not locally: push and read the `windows` job's step summary and its `windows-evidence` artifact.
- One colour path: `src/Ouro.UI.Windows/OuroPaint.cs` decides every fill, label and edge; controls never pick colours themselves. Under a contrast theme they draw the system's colours (`OuroUI.SystemPaint`).
- A new component: vendor its spec from core (`scripts/provenance.mjs`), add the control with an automation peer that says what its spec's `accessibility.windows` says, report through `OuroUI.Report`, add it to the Ouro Shop gallery, add its cases to `SpecCases.cs`, show each clause of its keyboard line in `tools/walk/keys.json`, and add a `spoken` and `pairs` entry in `tools/claims.mts`. CI fails until every claim the spec names passes.
- In code under `namespace Ouro.UI.Windows`, never write a `Windows.`-qualified name: it resolves to `Ouro.UI.Windows`. Use a `using` at the top of the file, or `global::Windows.…`.
- Person-only stays with the person: no door may run a person-only action for an agent. Turning on the person check (`docs/person-check.md`) is Ari's decision.
- **An app's main job takes as few taps as it needs.** Count the taps from opening the app to finishing its main job, and question any screen that can be passed with nothing changed on it. Core's [as few taps as the job needs](https://github.com/ourostack/ouro-ui-core/blob/main/standard/hx/fewest-taps.md) has the rule, the screens worth their tap, and the command that reviews numbered pictures of each step. The review blocks nothing.
- **"Ouro UI" means the whole family:** `ouro-ui-core`, `ouro-ui` (web), `ouro-ui-apple`, `ouro-ui-windows`, `ouro-ui-android` and `flow-review`, never one repository of it. When an Ouro UI requirement belongs in a different one of these repositories than the one you are in, route it there and ship it there (open the pull request or issue in that repository and link it); never mark it skipped, dropped or out of scope because it doesn't fit here.

<!-- ouro-ui:bar -->
**The bar, for people and agents alike** ([design craft](https://ui.ouroboros.bot/docs/design-craft/#the-bar)): would the people who made the Mac and the iPhone ship it? Whenever you scope or design something a person or an agent meets (a screen, a menu, a setting, a command, an action, a tool, a line of output):

1. Start from the jobs people do, in their words. Read a reference product's items, a service's functions or an API's fields as evidence of jobs, never as the list to build.
2. Make the first cut restraint: for each thing, name the job it serves and ask what breaks if it goes; if nothing does, leave it out and say why. Give each job one way in, not one per item or function, and extend the one that exists before adding another.
3. Build what is left well, the basics people use daily among it, for the person and for agents, with a result that says what it did.
4. Write how fresh people or fresh agents doing a real job will prove it, and rerun them after each small change.
5. Before you show a scope or design, follow the [`the-bar` skill](.agents/skills/the-bar/SKILL.md): a fresh agent that didn't write it checks every item against these steps, and you fix what it finds.
6. Never write a page's own layout: start from [Ouro UI's start](https://ui.ouroboros.bot/docs/installing/#start-a-new-app), whose page brings its column, margins and type, and give it your brand through tokens. Before you open a pull request, run [Ouro check](https://ui.ouroboros.bot/docs/guardrails/#the-screen-check) on every page you touched, at a phone's sizes first, and fix what it finds instead of waiving it.

**Asked to create a new app, site or service, separate from this repository's own?** Open [what a new app starts with](https://github.com/ourostack/.github/blob/main/agents/new-app-stack.md) before you answer. In your first reply, name the choices it lists and say which of them, if any, it marks as still open, even if you also have to ask what the app does or where it goes; leave out only the parts you know it won't have. A new app doesn't take this repository's stack by default. Running, changing or splitting up what is already here isn't a new app.
<!-- /ouro-ui:bar -->
