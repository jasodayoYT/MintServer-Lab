# MintLite 2.7.1 Spotify compatibility implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox syntax for tracking.

**Goal:** Keep MintLite's ad/tracker blocker enabled while allowing Spotify Web Player authentication, API, and audio CDN requests.

**Architecture:** Add a page-contextual Spotify host exception in `Blocker.IsBlocked`, tested using the existing headless self-test runner and a temporary blocklist. Update the release workflow to benchmark against the latest prior stable release and publish 2.7.1 through the existing main-only Release workflow.

**Tech Stack:** C# 10, .NET Framework 4.8, WebView2, GitHub Actions (Windows PowerShell), GitHub Releases.

**Spec:** `docs/superpowers/specs/2026-12-23-spotify-adblock-design.md`

## Global Constraints
- Keep the project on .NET Framework 4.8 / WebView2.
- Do not disable ad blocking globally or for the whole Spotify page.
- Do not allow all of `akamaized.net`.
- Preserve the user's existing `blocklist.txt` after self-tests.
- Use version `2.7.1` and the existing tag convention `mintlite-v2.7.1`.
- Do not claim live Spotify playback or Surface-device verification unless actually performed.

## Review Focus
- Spotify `spotify.com` API/auth subdomains are allowed only on the Web Player/sign-in origins.
- Spotify `scdn.co`, `spotifycdn.com`, and `spotifycdn.net` CDN hosts are contextually allowed.
- Known Spotify Akamai hosts are allowed, but unrelated `*.akamaized.net` hosts stay blocked.
- Spotify service hosts remain blockable from unrelated pages.
- Unrelated ad hosts remain blocked even while the top-level page is Spotify.
- Self-tests restore an existing user blocklist and clear the blocker's host cache by reloading rules.

---

### Task 1: Add a failing Spotify blocker regression test

**Files:**
- Modify: `src/Program.cs`
- Test: existing `--selftest-settings` invocation in `.github/workflows/mintlite.yml`

**Interfaces:**
- Consumes: `Blocker.Load()`, `Blocker.IsBlocked(url, pageHost)`, `Store.Dir`.
- Produces: deterministic assertions for Spotify hosts, non-Spotify hosts, and unrelated ads using an isolated temporary blocklist file whose original contents are restored.

- [ ] Add the regression assertions after the existing blocker checks. Seed a temporary blocklist with `spotify.com`, `scdn.co`, `spotifycdn.com`, `spotifycdn.net`, `akamaized.net`, and `ads.example.test`.
- [ ] Run the existing `--selftest-settings` command on Windows CI and confirm the Spotify-specific assertions fail before the fix while unrelated-blocking assertions pass.
- [ ] Commit the tests and design/plan documents on `mintlite-2.7.1`.

### Task 2: Implement contextual Spotify request allowlisting

**Files:**
- Modify: `src/Blocker.cs`
- Test: existing regression assertions in `src/Program.cs`

**Interfaces:**
- Consumes: the tests from Task 1.
- Produces: page-host predicate and Spotify-service-host predicate used by `Blocker.IsBlocked`.

- [ ] Implement a case-insensitive exact/suffix matcher for Spotify-owned host families.
- [ ] Restrict the exception to `open.spotify.com` and the explicit Spotify sign-in origin; do not add Spotify hosts to the global `SafeSuffixes` list.
- [ ] Add exact Spotify-branded Akamai hosts for audio/heads/video. Do not whitelist `akamaized.net` generally.
- [ ] Run `--selftest-settings` and confirm all Spotify allow/deny assertions pass.

### Task 3: Correct CI baseline and prepare 2.7.1 package

**Files:**
- Modify: `.github/workflows/mintlite.yml`
- Modify: `MintLite.csproj`
- Modify: `README.md`
- Modify: `CHANGELOG.md`

**Interfaces:**
- Consumes: Spotify blocker implementation from Task 2.
- Produces: release package version 2.7.1 and a Windows CI comparison against the latest earlier stable MintLite release.

- [ ] Discover stable `mintlite-vX.Y.Z` releases through `gh release list`, parse versions, and select the highest version lower than the build version.
- [ ] Download the selected release ZIP for E2E/performance comparison.
- [ ] Package only `docs/PLUGIN_API.md` so internal engineering notes are not added to the distributed ZIP.
- [ ] Set project and README version to 2.7.1 and add the changelog entry.
- [ ] Run the complete Windows workflow, including build verification, self-tests, E2E, performance comparison, and the release-download/SHA-256/extraction self-test on main.

### Task 4: Review and formal release

**Files:**
- Review: all changes in this plan.
- Release: GitHub Release `mintlite-v2.7.1`.

- [ ] Review the diff for scope, safety, and blocklist restoration.
- [ ] Merge the tested branch to `main` after branch CI passes.
- [ ] Confirm the main workflow succeeds and creates a non-draft, non-prerelease Release with `MintLite-2.7.1.zip` and `.sha256`.
- [ ] Verify GitHub's ZIP digest matches the SHA-256 file and the release self-test download/extract succeeds.
- [ ] Report any skipped CI step and all real-device tests that remain unverified.
