# MintLite 2.7.1 Spotify ad-block compatibility design

## Intent
Fix Spotify Web Player playback failures when MintLite's ad/tracker blocker is enabled, without turning off filtering for the Spotify page or weakening filtering on unrelated sites. Add a narrowly scoped exception for Spotify-owned application/CDN hosts, backed by regression tests. Also correct the release workflow's stale performance baseline.

## Evidence and current behavior
- The user confirmed that disabling MintLite's ad/tracker blocker makes Spotify Web Player playback work again.
- `MainForm.cs` installs request filters for Script, XHR, Fetch, Ping, and Other requests whenever blocking is enabled, and delegates matching to `Blocker.IsBlocked`.
- `Blocker.IsBlocked` currently applies the custom and built-in block rules without a Spotify Web Player context exception.
- Spotify's Web Player commonly relies on Spotify-owned `spotify.com`, `scdn.co`, and `spotifycdn.com` hosts, with specific Spotify-branded Akamai hostnames for audio delivery. Spotify does not publish a complete static allowlist, so this is a conservative compatibility set, not a guarantee covering every future endpoint.
- The current Actions workflow always downloads 2.5.0 for performance comparison, even though the latest stable MintLite release is 2.7.0.

## Approaches
1. **Contextual Spotify allowlist (chosen):** allow Spotify service hosts only while the top-level page is `open.spotify.com` (and the explicit Spotify sign-in origin). Preserve block rules for other sites and avoid allowing all of Akamai.
2. Disable filtering across the entire Spotify page: simpler but also disables ad/tracker filtering there, so it is broader than necessary.
3. Add Spotify domains to the global safe-host list: easy but weakens filtering for embedded Spotify resources on every site.

## Design
- Add a host-context check before applying blocklist rules. Spotify first-party domains are allowed only on the Spotify Web Player/sign-in origins.
- Allow Spotify's first-party `spotify.com`, `scdn.co`, `spotifycdn.com`, and `spotifycdn.net` host families in that context.
- Allow only known Spotify-branded Akamai audio/video hostnames; do not allow the whole `akamaized.net` domain.
- Keep unrelated blocked domains and generic Akamai subdomains blocked.
- Add deterministic self-tests using a temporary blocklist containing Spotify hosts, an unrelated ad host, and a generic Akamai rule. Restore the user's original blocklist after the test.
- Update the Windows CI performance comparison to select the highest earlier stable `mintlite-vX.Y.Z` release dynamically.
- Bump MintLite to 2.7.1 and document the fix.
- Keep internal engineering notes out of the distributed ZIP by packaging only the public plugin API document.

## Goals
- Spotify Web Player can authenticate and fetch playback resources with blocking enabled for the supported host set.
- Filtering stays active for unrelated hosts, generic Akamai hosts, and Spotify hosts when the user is on a non-Spotify page.
- CI tests cover both allowed and still-blocked cases.

## Non-goals
- Do not disable ad blocking for Spotify.
- Do not allow all of `akamaized.net` or all third-party telemetry.
- Do not change WebView2 DRM policy, media buffering, or autoplay policy without separate evidence.
- Do not claim live Spotify account playback was tested by CI.

## Constraints
- Keep the existing .NET Framework 4.8 / WebView2 stack and avoid new dependencies.
- Preserve user blocklist content and restore it after self-tests.
- Follow `project/MintLite/AGENTS.md`; never state real-device verification that was not performed.
