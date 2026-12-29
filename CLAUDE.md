# ToDon't Export

A simple, cross-platform, **download-only** exporter for Microsoft To Do, for non-technical people
(Microsoft To Do shuts down 2027-06-30). A family tech helper may walk someone through it by phone.

## Working rules (always)

- **Never `git push`** (branches or tags). Commit and tag locally; the owner pushes.
- **Use branches and tags freely** (owner's standing OK). Work on a branch off `main`
  (`spike/…`, `feat/…`, `fix/…`, `ci/…`), merge locally into `main` when done and tested.
  Releases get annotated tags `vX.Y.Z` (SemVer); tell the owner which branches/tags to push.
- **Security scan before every commit**: secrets, hostnames, emails, personal paths. A gitleaks
  pre-commit hook enforces this. **Never use `--no-verify`.** Assume the repo will become public.
- Host-specific or private details (hostnames, Gitea URL, runner names, local paths, accounts) go
  **only** in `CLAUDE.local.md`, which is gitignored. Never put them in tracked files.
- **Hardening by default**: pin CI actions to full commit SHAs, pin container images by digest,
  verify checksums of every download, prefer official sources (Microsoft, Gitea, upstream projects).
- Give the owner **one final ordered list of steps**. Never "do X... actually do Y".
- The owner is a DBA, comfortable with SSH and terminals, still learning CI/CD. Explain CI/CD choices.
- **Talk through decisions before building anything complex.**
- License **BSD-3-Clause**. Dependencies must be MIT/BSD/Apache-2.0 compatible; prefer none beyond the .NET BCL.

## ALWAYS explain everything to the end user

Every screen tells the person, in plain language:
- **what is happening now** and **why** (e.g. "Your browser will open so you can sign in to Microsoft.
  This program can only read your lists. It cannot change or delete anything.");
- **what each choice means** before they answer, and what pressing Enter picks;
- **exactly what was decided**, restated explicitly after every choice (e.g. name every chosen
  list, even when "all" was picked; never just a count), so there is never a question about what
  will happen;
- **what comes next** and roughly how long it takes;
- **what cannot be saved** and why (see "Not available from Microsoft" below);
- **what went wrong and what to do about it**, never a technical error;
- at the end: where the files are, what each one is, that they hold private data, and how to remove
  the app's access (https://account.microsoft.com/privacy/app-access).

Wording should be easy to read aloud over the phone: short sentences, numbered steps, no jargon.

## Fixed product decisions

- **Read-only**: delegated **`Tasks.Read` only**. Never request any other scope. `offline_access`
  was dropped on 2026-11-28: Microsoft's consent text for it says the app can "see and update" data
  "even when you are not currently using the app", which contradicts our download-only promise,
  and fewer permissions is better. Consequence: no refresh token (see "Sign-in expiry" below).
- **Download only**: never creates, changes or deletes anything in Microsoft. Only HTTP GET against
  Graph. The screen says this plainly before sign-in.
- **Personal Microsoft accounts** (`/consumers` authority). **Public client, no client secret.**
- **Tokens in memory only**, never written to disk, logs or crash output. Drop them when done.
- **Own Entra app registration** under the neutral name, so the consent screen names no other app.
  The client ID (not a secret) is built into the binary. Not linked to or branded as anything else.
  No mention of other projects in the app, docs or output (the reference's project name and "NAS"
  wording do not carry over).
- **Output folder private**: directory mode 700, files 600 on Linux/macOS.
- **No payment or sponsor prompts in the program, ever** (decided 2026-12-28): never stress
  people. Optional tips via Ko-fi are mentioned only in the README, the website footer, the Terms
  page and `.github/FUNDING.yml`; never in the program or the guide's steps. A hobby project:
  nothing is offered in return.
- **Plain-language messages only.** No stack traces, HTTP codes or Graph error text on screen.
  Technical detail may go into `export.json` → `problems` (same as the reference).

## Decisions made (2026-11-27)

| Topic | Decision |
|---|---|
| Name | **ToDon't Export**; file/artifact slug `todont-export` |
| Stack | **.NET 10 LTS** (supported to Nov 2028), C#, self-contained single-file publish per OS |
| Language | **US English only**; dates fit the task (US style to read, `YYYY-MM-DD` to sort) |
| UI | **Guided console**: numbered plain-language steps, "Press Enter to continue", easy to read aloud by phone. **Text first; a window (GUI, e.g. Avalonia) may be added later, so never make a choice that blocks it** (see "Code layout") |
| Sign-in | **Browser first** (auth code + PKCE, loopback `http://localhost` redirect), **device code fallback** if the browser can't be opened or the redirect fails. Browser launched with its stdout/stderr discarded (Chrome otherwise prints log noise into our window) |
| Compatibility | **Importer contract + PHP shape** (see below). Not byte-identical |
| Code signing | **Unsigned** + a clear step-by-step guide with screenshots for the Windows SmartScreen and macOS Gatekeeper warnings, plus `SHA256SUMS` |
| Distribution | Built on private Gitea CI; the owner publishes releases to the **public GitHub mirror** |
| CI | **Gitea Actions with act_runner (Docker)**: see "CI and releases" below |

Targets: win-x64, win-arm64, osx-arm64, osx-x64, linux-x64, linux-arm64. Publishing
(`dotnet publish src/TodontExport.Cli -c Release -r <rid>`) makes one self-contained, **trimmed,
compressed** single file per OS: 12–14 MB (was 73–80 MB untrimmed), no debug-symbol files. The
trim analyzer runs in every build (`EnableTrimAnalyzer`), so trim-unsafe code fails the build;
e.g. `JsonArray.Add` must get a `JsonNode`, never the generic `Add<T>` overload. All six build
from Linux; both macOS builds keep their ad-hoc signature after compression (checked 2026-11-28).
macOS arm64 binaries must be at least ad-hoc signed to run. **Spike result (2026-11-27, SDK
10.0.115 on Linux):** `dotnet publish -r osx-arm64|osx-x64 --self-contained -p:PublishSingleFile=true`
already embeds a valid ad-hoc signature (LC_CODE_SIGNATURE, CodeDirectory flag 0x2), so no extra
signing tool is needed in CI. **Windows x64 confirmed (2026-11-28, by the owner):** the published `v0.1.0` zip, following the
user guide (Unblock, Extract All, run, prompts) worked start to finish with no surprises.
**macOS: released as untested (decided 2026-12-27).** No Mac tester was available; the guide and
README say so and ask Mac users for feedback (GitHub Issues once the mirror exists).
**macOS start-up confirmed (2026-12-28):** `mac-check` passed on `macos-15` (Apple chip) and
`macos-15-intel` for `v0.1.0` (checksum, unpack, signature, `--version`, `--help`). Still
unconfirmed: the Gatekeeper first-run steps and a full run with sign-in by a real Mac user.
The owner has no Mac. Proposal (decide when building CI): a small smoke-test workflow on the public
GitHub mirror's free macOS arm64 runner that downloads the release build and runs it; all building
stays on Gitea. Gatekeeper screenshots for the user guide come from the first Mac user; until
then the Mac guide is text-only, based on Apple's support pages. Untrimmed single-file size is ~73–80 MB; trimming to be
evaluated.

## Export options (asked in the guided console)

Pressing Enter at every question = **everything + one HTML readable copy** (safest for a backup).

| Option | Default | Behavior |
|---|---|---|
| Include completed tasks? (y/n) | **y** | `n`: server-side `$filter=status ne 'completed'` together with `$expand` (confirmed by spike: accepted, no completed tasks leak, steps still expanded) |
| Download attachments? (y/n) | **y** | `n`: no files saved, but each attachment's name, size and type is still recorded (fetched without `contentBytes`) and marked not downloaded; the readable copy says so too |
| Which lists? | **all** | Numbered list of names; lists shared with the person are labelled "(shared with you)"; Enter = all, `m` = only own lists, `s` = only lists shared with me (m/s offered only when both kinds exist), or numbers like `1,3,5-7`; letters and numbers combine (`m,s` = all, `s,1` = shared + list 1). The chosen lists are then named one by one |
| Readable copies (CSV / HTML / PDF / Markdown) | **HTML** | Extra files next to `export.json`; never replace it |

- **Shared with me** = a list where Graph's `isOwner` is `false`. Who shared it is not needed.
  `isShared=true` + `isOwner=true` means the person shared their own list with others.
  **Confirmed by spike (2026-11-28)**: `/me/todo/lists` returns lists shared with the user, and
  their tasks are readable with `Tasks.Read`.
- **PDF** = no PDF library. The HTML copy is laid out for printing, and the app explains:
  open it → Print → "Save as PDF".
- **CSV**: one row per task (list, title, status, due, completed, importance, repeating, notes as
  plain text, steps joined). UTF-8 with BOM so Excel opens it correctly.
- Readable copies are **self-contained and inert**: task notes (Graph HTML bodies) are converted to
  plain text and escaped; no scripts, no remote images, fonts or links loaded automatically.
  The HTML carries a Content-Security-Policy (`default-src 'none'`); only http/https/mailto links
  are clickable.
- **Readable copy layout (decided 2026-11-28)**: both one file per format with all chosen lists
  (`todo-lists.html` / `.csv` / `.md`) **and** the same copies one file per list in `lists/`
  (e.g. `lists/08 Groceries.html`). Open tasks first, then finished tasks (folded away in the
  HTML under "Finished (N)", with a note that they must be unfolded to print). Due and finished
  dates shown as days without time-zone shift (To Do stores them as days); created and reminder
  times in this computer's time zone, named in the header. Attachments: clickable link to the
  saved file only, no previews. CSV cells starting with `= + - @` get a leading `'`.
- Readable copies are made from the saved export.json data, before manifest.json (so the manifest
  covers them). If making them fails unexpectedly, the export still completes and the finish
  screen says plainly that the copies were not made.

### Not available from Microsoft (explain this to the person)

The Graph API does not expose: list groups (folders), "My Day", who a list is shared with, manual
sort order, and Planner tasks shown in To Do (those live in Planner). Nothing can export these.

**Attachments on lists shared with the person** (owned by someone else) are refused by Microsoft
with `401 accessDenied` under `Tasks.Read`, even though the tasks themselves are readable
(observed 2026-11-28 in a real export). Question 2 says so up front; the finish screen counts
them separately (`SharedListAttachmentsNotAllowed`) and tells the person how to keep those files.

## Output format: importer contract + PHP shape

Reference implementation: `reference/ms-todo-export.php` (user doc: `reference/MS-TODO-EXPORT.md`).
An existing app imports `export.json`. **Do not invent a new format.**

### Importer contract (must hold for every export)

1. Top-level `lists` array; **every** list object has a `tasks` array (even if empty), or the whole
   file is rejected.
2. Fields it reads keep Graph's names, types and meaning:
   - list: `displayName`, `wellknownListName` (`"flaggedEmails"` is treated specially)
   - task: `title` (string, required), `status` (`"completed"`), `completedDateTime`,
     `lastModifiedDateTime`, `createdDateTime`, `dueDateTime`, `importance` (`"high"`),
     `recurrence` (any truthy value = repeating), `body { contentType "html"|"text", content }`,
     `checklistItems [ { displayName (string), isChecked, checkedDateTime } ]`
   - Times: Graph's `{ dateTime, timeZone }` objects or plain strings; no zone means UTC.
3. **Never write a top-level `format` key.** One specific value of it marks a different export
   format and is checked first, so we avoid the key entirely.
4. Our own additions go under a namespaced **`exporter`** key so they never collide with future
   Graph fields. Extra keys are allowed at any level and ignored by the importer.
5. Attachments and `manifest.json` are not read by the importer; they are for integrity and users.

### PHP shape (kept so existing tooling and habits keep working)

- Folder `ms-todo-export-<UTC Ymd-His>/` containing `export.json`, `attachments/`, `manifest.json`,
  plus any readable copies.
- `export.json` = `{exportedAt, source: "Microsoft Graph v1.0 /me/todo", exporter: {...},
  lists: [...], problems: [...]}`. `exportedAt` like `2026-11-27T16:13:00+00:00`.
- `exporter` = `{name: "ToDon't Export", version, options: {completed, attachments, lists: "all" |
  [list ids], readableCopies: [...]}}`. Attachments recorded but not downloaded carry
  `exporter: {downloaded: false}`.
- **Graph data passes through unchanged**, key order preserved (`JsonNode`/`JsonObject`). Added keys
  go where PHP puts them: list `exportIncomplete` (if any) then `tasks`; per task,
  `checklistItems`/`linkedResources` stay in place if returned by `$expand`, else appended;
  `*@odata.context` keys for those two removed; `exportProblems` (if any) then `attachments`
  appended. Attachment metadata = full attachment minus `contentBytes`, plus `file` when saved,
  or the list item plus `exportProblem` on failure.
- Pretty-printed UTF-8 JSON (4-space indent, `\n` line ends on every OS, `/` and accented letters
  unescaped). Characters outside the basic plane (emoji) are written as `\u` escapes by
  System.Text.Json: valid JSON, same text after parsing. PHP's escaping quirks (e.g. `\u` in
  `manifest.json`, `{}` → `[]`) are **not** required.
- Work happens in `ms-todo-export-…-incomplete/`, renamed to the final name only after
  `export.json` and `manifest.json` are written. Screens tell the person about a leftover
  `-incomplete` folder (Ctrl+C or a write error).
- With attachments off, the attachment list is requested with
  `$select=id,name,size,contentType,lastModifiedDateTime` (no file contents), falling back to the
  plain list without `contentBytes` if Microsoft refuses the `$select`.
- Attachment file name: `attachments/` + first 16 hex chars of `sha256(taskId + attachmentId)` +
  `-` + safeName (`[^A-Za-z0-9._ -]+` → `_`, trim spaces/dots, empty → `file`, max 120 bytes).
- `manifest.json` = `{exportedAt, counts: {lists, tasks, completed, steps, attachments,
  linkedResources, problems}, sha256: {relpath: hash}}`, keys sorted bytewise (ordinal), `/`
  separators on every OS, covering every file except `manifest.json` itself.
- Graph behavior: paging via `@odata.nextLink`; `$expand=checklistItems,linkedResources` with
  per-task fallback only if the expanded request is refused (400); retry 429/5xx honoring
  `Retry-After` (else `min(60, 2^attempt)`), up to 8 attempts; partial lists marked
  `exportIncomplete`; non-fatal failures recorded in `problems` and the export carries on.
- **`$expand` omits empty collections** (spike 2026-11-28): a task with no steps has no
  `checklistItems` key at all; tasks with steps get the full array, identical to the per-task fetch.
  So after a successful `$expand`, a missing key means empty: append `[]` (at the end, where PHP's
  per-task fallback would have put it) instead of fetching per task. Same output as PHP, far fewer
  requests. Same for `linkedResources`: **confirmed** with a flagged-email task (key present with
  the link when it has one, matching the per-task fetch).
- **Sign-in expiry** (no refresh token): Microsoft also answers 401 for single items that are not
  allowed (see shared-list attachments), so on a 401 first make one small check request
  (`me/todo/lists?$top=1`). If it works, the item is recorded as a problem and skipped, with no
  sign-in prompt. Only if the check fails too: pause, explain in plain language that Microsoft
  wants a quick re-check, run the browser sign-in again (usually one click; device code fallback),
  then retry the request once. Never lose work already downloaded.

### Tests

- Contract tests: every list has `tasks`; required fields present with Graph types; no top-level
  `format`; `exporter` present.
- Golden test (`GoldenTests.cs`, **implemented**): runs the PHP script and our exporter (all
  options on) against the same local fake Microsoft server (PHP via its `MSTODO_LOGIN_BASE` /
  `MSTODO_GRAPH_BASE` overrides; ours via `ServiceEndpoints`). Compares `export.json` as data,
  including key order, after removing `exporter`/`exportedAt` and treating `{}` as `[]`; also
  manifest counts and attachment hashes. Skips itself when PHP or `reference/` is missing (CI).
  Verified to fail when a detail is broken.
- **Real-data validation (2026-11-28, by the owner):** a full export (11 lists, 7,164 tasks)
  compared with the PHP tool's export from 2026-11-23: identical key sets and value types at
  list, task and step level; 7,131 of 7,141 tasks byte-identical, every difference a real edit
  made in To Do in between; manifest hashes verify; the same 3 shared-list attachments were
  refused for the PHP tool too. The existing importer accepts the output as is.
- **Second cross-check (2026-11-28, trimmed release build):** same account, minutes apart, against
  the fixed PHP tool: 11 lists, 7,164 tasks, 7,161 byte-identical, the other 3 differ only in
  `exportProblems` wording (the same 3 attachment 401s); counts and all manifest hashes verify.
  The PHP tool now also treats a missing `checklistItems`/`linkedResources` under `$expand` as
  empty. The local `reference/` copy was refreshed with that version (2026-11-28) and the golden
  test passes against it.

## More decisions (2026-11-27)

- **Output location**: the user's Documents folder by default. The full path is shown at the end,
  with an offer to open the folder.
- **`reference/` stays local only** (gitignored; it names another project). Test data derived from
  it must be scrubbed of that name before it is committed.
- **Targets**: win-x64, win-arm64, osx-arm64, osx-x64, linux-x64, linux-arm64.
- **Public mirror: GitHub** (Releases page for downloads). The owner pushes and uploads.
- **Language: US English only** (decided 2026-11-28): US spelling everywhere (screens, docs,
  comments and our own code names, e.g. "canceled", "toward", "checked off").
- **Dates fit the task**: US style "Tue, Dec 1, 2026" / "4:00 AM" where people read (screens, the
  web page and plain-text copies); sortable `2026-12-01` / `2026-11-01 04:00` where data may be
  sorted (the CSV copy, folder names, export.json keeps Microsoft's ISO values). .NET's own API names (e.g. `CancellationToken`)
  are left as they are.
- **Entra app**: registered in a dedicated tenant ("ToDon't Export", owned by a project-only
  Microsoft account), Personal Microsoft accounts only, redirect `http://localhost` (mobile &
  desktop), public client flows on, permission **`Tasks.Read` only**.
  Application (client) ID: `bc19afd4-7354-4ccd-a969-3043aabebeac` (public, not a secret).
- **Later (when the GitHub mirror exists)**: add Terms and Privacy URLs (pages in the repo) to the
  app registration, which removes "The publisher has not provided links to their terms" from the
  consent screen. Optionally a neutral logo (otherwise it shows "TE").

## Sign-in screens the user sees (for the user guide; observed 2026-11-28)

1. Microsoft "Choose an account" (we send `prompt=select_account`).
2. "Are you trying to sign in to ToDon't Export? Only continue if you downloaded the app from a
   store or website that you trust." → guide: normal; click Continue if downloaded from the
   official page.
3. First time only: consent "Let this app access your info?" with an **unverified** label and
   "Read your tasks and plans" ("read tasks assigned to you and plans (and tasks in them) shared
   with or owned by you"), plus a note that the publisher has not provided terms links.
4. Our own page: "You are signed in. You can close this tab..." (friendlier version in place).
5. Code sign-in (device code): Microsoft showed the permission screen again even though the
   browser sign-in had already been approved (observed 2026-11-28). The guide should say this
   is normal; the code screen already tells people to click Accept.

## Code layout

- `src/TodontExport.Core`: the engine (options, choice parsing, sign-in, Graph reading, export,
  readable copies, files). **Never touches `Console`.** It reports progress and asks for decisions
  through return values, callbacks or `IProgress<T>`, so a GUI front end can reuse it unchanged.
- `src/TodontExport.Cli`: the text front end (`todont-export` executable). **All screen wording**
  lives in `Screens.cs`; `ConsoleUi` wraps text and reads answers from a `TextReader`/`TextWriter`.
- `tests/TodontExport.Tests`: MSTest (MIT). Screens are tested by feeding typed answers.
- `spikes/`: throwaway experiments kept for reference; not part of the product.
- Shared settings in `Directory.Build.props` (warnings are errors, NuGet lock files, version).
- Build order: 1 skeleton + questions ✅, 2 sign-in + list choice ✅, 3+4 export.json, manifest
  and attachments ✅ (built together), 5 readable copies ✅, 6 polish ✅, 7 CI ✅ + `v0.1.0`, 8 user guide ✅
  (`docs/USER-GUIDE.md`, linked from `README.md`; text only for now: add Windows SmartScreen and
  macOS screenshots when available; mentions Smart App Control, which has no "Run anyway").
- Polish (step 6): if Microsoft cannot be reached 3 times in a row, reading pauses with a plain
  "No connection to Microsoft… press Enter to try again (q = stop)" and nothing read is lost; a
  last-resort catch shows plain words only (technical details only with `--details`); leftover
  `-incomplete` folders from earlier runs are named on the welcome screen (never deleted
  automatically); `--help` / `--version`; no log file (it would hold private data).

## CI and releases (Gitea Actions)

- Workflow: `.gitea/workflows/build.yml`, runner label `todont-linux` (Docker mode).
- **No third-party actions.** The job runs in the official image
  `mcr.microsoft.com/dotnet/sdk:10.0.404` pinned by digest (runtime 10.0.15, same as the dev
  machine's SDK; the lock files record the runtime-linked ILLink version, so a mismatched image
  fails `--locked-mode` loudly). Code is fetched with plain `git` and the job token.
- Every push: `dotnet restore --locked-mode`, then build + all tests (the PHP golden test skips
  itself in CI). On a `v*` tag additionally: tag must equal `<Version>` in
  `Directory.Build.props`; publish the six targets; `build/package.cs` makes
  `todont-export-<ver>-<rid>.zip` (Windows, macOS) / `.tar.gz` (Linux), each with a
  `todont-export-<ver>/` folder holding the program, `README.txt` (from `build/README.txt`) and
  `LICENSE.txt`; program mode 0755; times from `SOURCE_DATE_EPOCH` so archives are byte-identical
  on rebuild; `SHA256SUMS`; `build/release.cs` creates a **draft** Gitea release and attaches
  everything. The owner checks the draft and publishes it by hand.
- `build/` has its own empty `Directory.Build.props` so the CI scripts don't inherit app settings.
- **`nuget.config` allows only nuget.org** (package source mapping `*` → nuget.org). Reason
  (2026-11-28): Ubuntu's .NET ships its own rebuilt `Microsoft.NET.ILLink.Tasks` in
  `/usr/lib/dotnet/library-packs`; NuGet used it silently, the lock file pinned Ubuntu's hash, and
  CI (official package) failed `--locked-mode` with NU1403. Lock files must always pin
  Microsoft's official packages; never regenerate them with a machine-local package source.
- Downloads are about 6-7 MB each.
- To update the SDK image: pick a newer exact tag, look up its digest, update `build.yml`, and make
  sure the dev machine's .NET runtime matches (or regenerate the lock files).

## Public repo (GitHub), decided 2026-12-27

- **Fresh public history**: the private Gitea repo keeps the full history (its commits carry the
  owner's real email). The public repo gets its own short history on a local orphan branch
  `public`: one commit per update, made by `build/public-snapshot.sh <ref> "<message>" [<version>]`
  from the files of a private commit or tag, signed with the owner's GitHub noreply address from
  `git config todont.publicEmail` (local only). With a version it adds the annotated tag
  `public/v<version>`, pushed as `v<version>`. The script refuses to reuse a tag and fails if the
  real email shows up in the public history.
- **Path to GitHub**: a second Gitea repo (the public one, see CLAUDE.local.md) receives the
  `public` branch as its `main` plus the public tags; its Gitea **push mirror** forwards
  everything to the GitHub repo under the owner's personal account. Never push `main` or private
  tags to the public Gitea repo.
- **Releases on GitHub**: the files built by Gitea CI (already checked) are uploaded by hand, so
  they are byte-identical on both sites and one `SHA256SUMS` covers both.
- **`.github/workflows/mac-check.yml`**: runs only on GitHub (Gitea ignores `.github/` because
  `.gitea/workflows` exists). Started by hand with a version; on `macos-15` (Apple chip) and
  `macos-15-intel` it downloads the release, checks `SHA256SUMS`, unpacks with `ditto`, checks
  the signature and runs `--version` / `--help`. No third-party actions, read-only permissions,
  the input passed via env and validated. Cannot test Gatekeeper (curl sets no quarantine) or
  sign-in.
- `docs/PRIVACY.md` and `docs/TERMS.md`: for the Entra app's Privacy and Terms URLs (GitHub
  addresses of those pages). `SECURITY.md`: GitHub private vulnerability reporting.

- **Status (2026-12-28)**: repo **public**, `v0.1.0` released on GitHub, private vulnerability
  reporting on, website live. Earlier (2026-12-27): GitHub repo created; fine-grained token (only that
  repo; Contents + Workflows read/write; 1 year) stored in the public Gitea repo's push mirror
  (sync on push); Actions off in the public Gitea repo; public history (2 commits, tag `v0.1.0`)
  mirrored and verified. GitHub settings done: Wikis/Projects off, Issues on, Actions limited to
  the owner's own (none used), workflow token read-only.
- **Updating the public repo**: `build/public-snapshot.sh main "<message>"` (add `<version>` for a
  release, using the private tag as `<ref>`), then the owner runs `git push public` (the remote's
  push rules send only `public` → `main` and `public/v*` → `v*`).
- **Go-public checklist** (when the owner decides):
  1. GitHub: Settings → General → Danger Zone → change visibility to Public.
  2. Settings → Code security → turn on Private vulnerability reporting.
  3. Releases: create `v0.1.0` from the tag, attach the 7 Gitea-built files, description from
     the Gitea release plus the Windows Unblock tip; publish.
  4. ✅ (2026-12-28) mac-check passed on both Macs; wording changed to "starts on Mac".
  5. ✅ (2026-12-28) Entra app → Branding & properties: home page https://todont-export.com,
     Terms `/TERMS.html`, Privacy `/PRIVACY.html`; publisher domain todont-export.com.
  6. ✅ (2026-12-28) Real GitHub links in the guide, README, Privacy, Terms, the release README
     and the release description (with the Windows Unblock tip).

## Website (GitHub Pages), decided 2026-12-28

- Served by GitHub Pages from `main` → `/docs` (no build workflow of ours). Domains
  `todont-export.com` (main) and `todontexport.com` (forwards to it), bought with WHOIS privacy and
  auto-renew: **never let them lapse** (the name is printed in guides and on Microsoft's consent
  screen). Custom domain via a committed `docs/CNAME` (never set only in GitHub's UI: the push
  mirror force-pushes and would wipe a commit made on GitHub).
- `docs/index.html` (home, download buttons), `docs/_layouts/default.html` (shared header and
  footer for the Markdown pages), `docs/style.css`, `docs/favicon.svg`, `docs/_config.yml`
  (kramdown GFM so heading anchors match GitHub's). No scripts, cookies, tracking, web fonts or
  external requests; CSP `default-src 'none'`.
- **Publisher domain** (2026-12-28): `todont-export.com` verified in the Entra tenant by a DNS TXT
  record (`MS=ms…`, keep it **permanently**) and set as the app's publisher domain, so the
  consent screen names it. Not the tenant's primary domain.
- **Live (2026-12-28)** at https://todont-export.com (`www` → apex; `todontexport.com` forwards by
  the registrar: http only, 302; the registrar offers nothing else, accepted). GitHub's own Pages workflow needed "Allow actions created by GitHub"
  in the repo's Actions settings (still no third-party actions). If Pages ever stops building,
  re-save the Pages source (toggle the folder and back) to start a build.
- **On every release**: update `version:` in the front matter of `docs/index.html` (the download
  buttons link to that version's files).

## Commit safety tooling

- `.githooks/pre-commit` (enabled with `git config core.hooksPath .githooks`) runs
  `gitleaks git --pre-commit --staged` twice: with `.gitleaks.toml` (gitleaks' default secret rules)
  and with `.gitleaks-personal.toml` (emails, home-folder paths, private IPs, internal hostnames).
  They are separate because gitleaks' default allowlist hides `/home/...` matches when combined.
  It then checks the staged diff against
  `.git/info/private-patterns`, a local file (never tracked) listing the owner's own hostnames,
  usernames and similar. The commit is blocked if gitleaks is missing or anything matches.
- Requires gitleaks ≥ 8.25 (for the `[[allowlists]]` config syntax).
