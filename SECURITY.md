# Security Policy

## Reporting a vulnerability

Use GitHub's private **Report a vulnerability** flow in the repository's
Security tab when available. Include the affected version or commit,
reproduction steps, impact, and the smallest safe diagnostic output needed to
confirm the issue.

Do not place credentials, tokens, cookies, account identifiers, private paths,
raw app-server responses, or other sensitive data in a public issue. If private
reporting is unavailable, open a public issue containing no sensitive details
and ask the maintainer to establish a private channel.

There is no guaranteed response or remediation timeline until the repository
owner publishes one.

## Credential and process boundary

Usage Indicator for Codex relies on authentication already managed by a local
Codex CLI. The selected launcher may be a separately installed CLI or an
accessible Codex Desktop runtime below `%LOCALAPPDATA%\OpenAI\Codex\bin`; the
signed WindowsApps package is never opened or modified. The companion starts
only the selected `.exe` or `.cmd` launcher with `app-server --stdio` and sends:

- `initialize`;
- `account/read` with `refreshToken: false`; and
- `account/rateLimits/read`.

Optional reset-credit expiry is parsed only from the
`rateLimitResetCredits` data returned inside that existing
`account/rateLimits/read` result. It does not cause another app-server or
network request, and the companion does not call private ChatGPT HTTP
endpoints. Only the earliest valid future expiry among returned available
detail rows can be displayed; credit counts are not displayed.

It does not read credential files, browser profiles, tokens, or Codex Desktop
package files. It does not perform login, logout, token refresh, authentication
changes, model requests, thread or turn requests, CLI installation/update, or
Codex Desktop modification.

For startup and window compatibility, it reads only the current user's Windows
AppModel package-registration keys to discover installed `OpenAI.Codex` package
family and application identifiers. It does not open the signed package payload
or manifest. Invalid discovered identifiers fail closed before Task Scheduler
registration. The event trigger includes at most sixteen validated discovered
AppUserModelIds. Automatic trigger refresh is restricted to an enabled task
whose executable and arguments are positively recognized as owned; disabled or
foreign same-name tasks are preserved.

`CODEX_CLI_PATH` is a code-execution trust boundary. It must point to an
absolute launcher the user trusts. The companion does not download, repair, or
authenticate that launcher. An explicit override is authoritative and fails
closed if it cannot be used.

`CODEX_USAGE_SOURCE` only restricts automatic candidate discovery to `auto`,
`desktop`, or `path`; it never supplies a command or executable path. Diagnostic
output uses controlled stage/category values and redacts ordinary user profile
roots. It does not include stderr, raw RPC responses, tokens, or account
identifiers.

An account value returned by the CLI is transformed into a deterministic,
truncated SHA-256 fingerprint used only in memory to keep account and rate-limit
responses scoped together. Predictable identities may still be guessable, so
the fingerprint is account-derived data. It, the source identity, tokens, and
usage values are not written to settings or logs.

The canonical settings file contains only enabled state, layout offsets, and
the non-sensitive credit-expiry display preference. A retained legacy settings
file has the same boundary. Neither is a credential store.

Reports requiring credential collection, raw authenticated responses, or
weakened process boundaries must be rejected or redesigned around synthetic
data.

## Installer and update boundary

The installer is per-user, writes application files only below
`%LOCALAPPDATA%\Programs\UsageIndicatorForCodex`, and adds only its `bin`
directory to the current user's `PATH`. It records ownership only when it adds
that exact entry. Uninstall must not remove a matching PATH entry that existed
before installation.

Update checks use an explicitly configured GitHub repository URL compiled into
release builds. The owner is derived from build configuration or repository
metadata and is never guessed.

`check-update` retrieves stable release metadata only. For `update`, the stable
native launcher executes a version-matched, process-specific cached copy of the
standalone UpdateHost outside the installation directory. The host requires
exact versioned installer and checksum asset names, binds the checksum record to
the installer filename, and verifies SHA-256 before graceful process stopping.
It then runs the verified installer in guarded private `/CLIUPDATE` mode and
independently validates installer-owned version state plus the installed host
and GUI versions before reporting success.

Private `/CLIUPDATE` requires an existing complete bootstrap-v1 installation,
an exact protocol version, and a recorded absolute install path matching the
resolved installer path. It skips stable-launcher replacement, startup choices,
PATH ownership mutation, and post-install launch. Silent first installation and
unsupported bootstrap versions fail closed. Fresh installs and the one-time
legacy transition remain interactive. Compatible updates never force-terminate
the application, never use `/DIR`, and never request automatic installer
restart.

A distinct per-user mutex is acquired before update network access and held
through validation and any conditional restart. Concurrent update commands are
rejected with `An update is already in progress.`; `check-update` is not locked.
Validated installer exit `3010` is propagated without restarting the companion.
Post-installer failures include the installer log path.

Task Scheduler ownership is positive, not name-only. The canonical
`UsageIndicatorForCodex` task is recognized only when it runs either the exact
expected `UsageIndicatorForCodex.Gui.exe --background` path or the exact
sibling `UsageIndicatorForCodex.exe --background` path. Recognized
launcher-backed tasks are migrated to the direct GUI form. Foreign canonical
and legacy tasks are preserved. Ownership collisions return exit code `2`;
operational inspection failures return `1`. Disable and uninstall remove only
positively recognized owned tasks. The sibling launcher form is an internal
upgrade compatibility rule, not a public command interface.

Repository URL handling, GitHub release parsing, asset selection, temporary
downloads, checksum verification, process stopping, installer launch, PATH
ownership, Task Scheduler, and uninstall behavior are security-sensitive
boundaries.

## Release trust

The release contract contains only:

```text
UsageIndicatorForCodex-Setup-v<version>.exe
UsageIndicatorForCodex-Setup-v<version>.exe.sha256
```

The exact version comes from canonical repository product metadata, must match
the release tag, and the release still contains exactly two public assets.

The installer displays the repository `LICENSE` and installs its byte-identical
copy as `app\LICENSE.txt`. CI rebuilds the self-contained application,
single-file UpdateHost, and installed launcher, validates installer invariants,
asset names, license content, and the checksum, then uploads exactly those two
public assets. UpdateHost is packaged inside the installer, never as a third
release asset.

Public builds are unsigned and do not provide an Authenticode publisher
identity. Windows may show SmartScreen or unknown-publisher warnings. Obtain
releases from the intended repository and exact tag, and do not disable
system-wide security protections merely to run the companion.

SHA-256 proves that downloaded bytes match a checksum record. A checksum from
the same release does not independently authenticate the publisher or protect
against compromise of that repository/release, because an attacker able to
replace the asset may also replace its checksum.

## Supported security scope

Security fixes are evaluated against current source and the self-contained
Windows x64 installer documented in the README. Platform and bundled runtime
support end when their upstream support ends. Windows 11 Arm64 is permitted by
the installer through x64 emulation but remains unverified; Windows 10 is
unsupported.
