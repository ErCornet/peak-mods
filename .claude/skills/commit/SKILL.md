---
name: commit
description: Commit the current changes locally - verify the build, bump the version of each mod that changed (semver), commit (never push). Use when the user types /commit, optionally with a bump level (major, minor, patch, none) and/or a short summary.
argument-hint: "[major|minor|patch|none] [summary]"
disable-model-invocation: true
---

# /commit: version and commit

Commits what is in the working tree, locally. Invoking `/commit` is the user's explicit request to commit,
so do not ask for confirmation again unless a check below fails or something looks wrong.
It **never pushes**, and never uploads to Thunderstore: the user does both themselves.

Arguments: `$ARGUMENTS` (optional). A first word of `major`, `minor`, `patch` or `none` forces the version bump;
any remaining text is a hint for the commit subject.

Each mod is a folder holding a project of the same name (`<Mod>/<Mod>.csproj`, e.g. `ClimbersHud/`), and has its **own version**,
bumped only when its own shipped files change.

## 1. Inspect

Run in parallel:

```bash
git status --short
git diff HEAD --stat
git log --oneline -10
```

Before the first commit of the repo there is no `HEAD`: use `git diff --cached --stat` and `git diff --stat` instead.

- Nothing to commit? Say so and stop.
- Read the full diff (`git diff HEAD`, plus untracked files) so the commit message and bump describe the real change.
- Note which mods have **shipped changes**: the code, the `.csproj`, `README.md` and `package/` (all go in the Thunderstore zip).
  In a mod folder, only `CHANGELOG.md` and `CLAUDE.md` are not shipped.
  Changes outside the mod folders (`deploy.sh`, skills, docs) ship in no mod.
- Note what is **already staged** (`git diff --cached --name-status`): a commit takes everything staged,
  not only the paths given to `git add`.
- **Never stage**: `bin/`, `obj/`, `dist/`, `*.dll`, decompiled game code, credentials or tokens, files in the scratchpad.
  If one shows up as tracked or staged anyway, stop and tell the user.
- **No personal information** in anything shipped (plugin `Guid`, texts, README, manifest, file paths): no real name, user name,
  email or home folder path. Each mod's `.csproj` needs a `PathMap` so the DLL holds no local path. If some is found, stop and tell the user.
- Unrelated or half-finished changes mixed in (e.g. debug code, a file the user did not mention)? Ask before including them.

## 2. Bump the version (semver)

For **each mod with shipped changes**, and only those, its version lives in **three places that must stay equal**:

- `<Mod>/<Mod>.csproj` → `<Version>X.Y.Z</Version>`
- `<Mod>/package/manifest.json` → `"version_number": "X.Y.Z"`
- `<Mod>/Plugin.cs` → `[BepInPlugin(Guid, "<name>", "X.Y.Z")]`

```bash
grep -nE '<Version>|"version_number"|\[BepInPlugin' <Mod>/<Mod>.csproj <Mod>/package/manifest.json <Mod>/Plugin.cs
```

If they already differ before the bump, stop and ask which version is right.

Pick each mod's level from its own changes since its last version bump. A forced level from the arguments applies to the mods
with shipped changes; when several mods changed and the forced level clearly fits only one of them, ask.

| Level | When |
| --- | --- |
| `major` | A big break for players: a major feature removed or the mod reworked. Only when the user asks for it. |
| `minor` | New feature, new setting, new HUD line, new event or effect. Also a renamed or removed setting, as players lose its saved value. |
| `patch` | Bug fix, fix for a game update, default-value tuning, text/layout tweak, README or icon change, performance, refactor. |
| `none` | Nothing shipped changes: `CLAUDE.md` files, skills, scripts, `.gitignore`. |

Reset lower parts on a bump (1.1.3 → 1.2.0). A mod committed for the first time keeps the version it has.
If the mod's version was already bumped in an earlier unpushed commit for this same release, do not bump it twice.

Never change the plugin's `Guid`: it names the player's config file, so their settings would be lost.

## 3. Verify

```bash
./deploy.sh package <Mod>     # for each mod with shipped changes
bash -n deploy.sh             # when it changed
```

Each build must succeed with no warnings, and make `<Mod>/dist/<Mod>-X.Y.Z.zip` with the new version.
If a check fails, stop, show the errors and do not commit. This does not touch the game folder.

## 4. Commit

Stage the intended files explicitly by path (`git add <paths>`, never `git add -A` / `.`), then commit with a HEREDOC.
Message style:

- Subject: imperative, capitalized, no prefix, no trailing period, ≤ 60 chars (e.g. `Show teammates' stamina in the HUD`).
- Body (when there is more than one change): a blank line, then short `- ` bullets of what changed for the player or the code,
  and `Version X.Y.Z` as the last bullet when bumped (`Climber's HUD version X.Y.Z` when the commit is not clearly about one mod).
- End with the attribution trailer from the current system reminder (e.g. `Co-Authored-By: ...`), if one is given.

If the changes are clearly independent (e.g. a feature and an unrelated tooling change, or changes to two mods), make one commit
per topic; each mod's version bump goes with its own shipped change. Before each commit, check `git diff --cached --name-status`
holds exactly that topic's files: unstage the others (`git restore --staged <paths>`, or `git rm --cached <paths>` before the
repo's first commit) until their own commit.

Do not create git tags. Do not push (`git push`), even when the branch is ahead of its remote.

## 5. Report

One short summary: commit hash(es) and subject, each mod's version change (`Climber's HUD 1.0.0 → 1.1.0`, or "no bump" with
the reason), and how many commits the branch is ahead of its remote, if it has one. Mention that the game still has the old build
until `./deploy.sh dev <Mod>`, and that Thunderstore is not updated until the user uploads the new zip.
