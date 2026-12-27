# Releasing

**Releases go out by themselves.** Merge your pull request and stop there. Don't hold a merge for a release, start one or tag one.

When CI ends on `main`, [`release.yml`](.github/workflows/release.yml) looks for the newest commit whose own run passed. If something
apps get has changed since the last release, it builds that commit, tags it and publishes:

- the GitHub release, with the pull requests' titles as its notes, `Ouro.Actions` and `Ouro.UI.Windows` as `.nupkg`, core's specs and
  tokens, and the Ouro Shop sample as an MSIX signed with a certificate made in the run (its public `.cer` beside it);
- both packages on [nuget.org](#nugetorg) and on GitHub Packages (`https://nuget.pkg.github.com/ourostack/index.json`).

The site's Windows pages follow by themselves, through
[`kit-pin.yml`](https://github.com/ourostack/ouro-ui/blob/main/.github/workflows/kit-pin.yml) in ourostack/ouro-ui.

- **The version follows what changed** ([`scripts/next-release.mts`](scripts/next-release.mts)). While the kit is 0.x, new public API or a
  pull request titled `Breaking:` raises the minor version, and anything else the patch. It can't see a new enum value, or a change in
  what existing API does that breaks an app, so title a breaking one `Breaking:`.
- **No file holds the version.** The run passes it to the build. `0.0.0-dev` in `Directory.Build.props` is what every other build gets.
- **The README, a test, a tool or the sample alone releases nothing.** `SHIPPED` in the same script lists what counts.
- **Its notes are the pull requests' titles,** so write a title an app's builder can understand. To say more, such as an upgrade step,
  edit the release afterwards (`gh release edit vX.Y.Z --notes-file <notes>`). `docs/releases` holds the notes up to v0.12.1.

## When one doesn't go out

An issue titled "An Ouro UI for Windows release didn't go out by itself" says why. It opens when a step fails, or when merged work has
waited 3 hours without a commit to release, or when nuget.org hasn't listed a release 3 hours after it went out. It closes when a release
goes out, or when nothing waits and nuget.org lists the newest one.

- If the kit failed, fix it on `main`, and the next passed commit is released.
- If GitHub, nuget.org or the network failed, start the failed jobs again: `gh run rerun <run id> --failed`. It carries on where the
  release stopped, with the same packages.
- If nuget.org doesn't list a release, its own check of the package failed or stalled. If it failed, nuget.org emailed the reason to the
  owner: fix the cause on `main`, and any newer version that nuget.org lists settles it. If it stalled, look at
  [status.nuget.org](https://status.nuget.org), then use "Contact support" on the package's page.
- A version tag with no release stops the next one: delete the tag.

To start a release without waiting for CI to end: `gh workflow run release.yml`. It still releases only a commit that passed.

## What a release can't prove yet

The free `windows-latest` runner is Windows Server. It has no App Actions runtime, no On-device Agent Registry and
no Mica. So CI proves the package registers its App Actions and MCP server, and that both doors behave, but not
that Windows lists them to agents. A Windows 11 client check (build 26220.7262 or later) would add:

- `ActionCatalog.GetAllActions()` listing the two App Actions and not the person-only one;
- `odr.exe mcp list` listing the MCP server, and an agent calling it through the registry;
- the window drawn on Mica, and its screenshots.

Until then, the release notes say so.

## nuget.org

Since v0.12.1 the release workflow publishes `Ouro.Actions` and `Ouro.UI.Windows` to nuget.org with
[Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing): `NuGet/login` trades the
run's GitHub OIDC token for an API key that lasts an hour, so the repository holds no NuGet secret. The packages belong
to the nuget.org account `arimendelow`, whose Trusted Publishing policy `ouro-ui-windows release` allows repository
`ourostack/ouro-ui-windows`, workflow file `release.yml`, any environment, to push `Ouro.Actions` and
`Ouro.UI.Windows*`. Renaming `release.yml`, moving the repository or adding a package outside those names needs the
policy edited first, at https://www.nuget.org/account/trustedpublishing. Every push uses `--skip-duplicate`, so a
rerun of a release that already reached nuget.org passes.
