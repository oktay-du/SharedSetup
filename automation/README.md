# Refresh Windows installers

The refresh job reuses the **approved app version** and rebuilds its outer Windows installer. It never publishes an app, creates a draft, edits a tag or runs the application. Changes to program files still require the app's normal source build and approval.

## Normal build and first release

1. Build and test the program in its own repository. Stage the clean program directory, profile, reviewed migration inventory and SHA-256 of the source archive.
2. Run [Pack.ps1](../Pack.ps1) or [the packaging action](../.github/actions/package/action.yml) with the normal build. Omit the engine tag for the latest stable version. Keep prior locks for revision checks. Do not feed a legacy installer into the program directory.
3. After human approval, distribute the verified SharedSetup installer as the single versioned Windows x64 setup asset. This becomes the source of program files for later refreshes. A repository with no such release yet receives a waiting message and no success receipt. The private command below can test the same operation before publication.

## Automation

Each consumer pins the reviewed refresh action to a full commit SHA. The runtime engine is resolved separately from the latest stable SharedSetup release, so a compatible new engine does not require editing six pins. Change the action revision only when the automation code changes.

- On a stable SharedSetup release, `notify-apps.yml` can dispatch the six consumer workflows. The optional SharedSetup secret `SHAREDSETUP_DISPATCH_TOKEN` needs Actions write access to only those six repositories. It does not need Contents write access. Never put it in a workflow file.
- Each consumer also checks independently on its own schedule and on main pushes. The manual trigger can repeat a previous check. Do not rely on an inactive repository's schedule alone.
- Only a successful run of the same consumer workflow on main counts. Failed builds retry at the next check. Expired receipts can cause an extra rebuild. A lower engine generation or a changed release hash under a recorded tag stops the job. A successful receipt records both input hashes and the candidate hash.
- The previous EXE is read as data. The job checks the GitHub asset digest, engine prefix, ZIP boundary, index, file names and each file digest. It preserves the app ID, version, revision, profile, migration inventories and program bytes. It runs only the verified new setup with `--info`, `--plan install` and `--ui-check`. The lock identifies the approved input installer hash as such.
- Set a distinct random repository secret `SHAREDSETUP_ARCHIVE_PASSPHRASE` of at least 24 characters to keep encrypted ZIP candidates for 14 days. Store it separately in a password manager. Decrypt the downloaded file locally with `gpg --output candidate.zip --decrypt candidate.zip.gpg`. Without a passphrase a public repo uploads only a checksum receipt. A private repo can retain plaintext build artifacts for its readers.
- Review tests, migration data, checksums and signing requirements before authorizing a separate distribution step. For a signed application channel, create a new detached signature for the candidate. Never reuse an earlier signature or overwrite a previously approved asset.

## Local verification

Use Python 3.11+, PowerShell 7.2+, GitHub CLI and Windows x64. Keep private installers and credentials outside all checkouts.

```powershell
python -B -m unittest discover -s automation/tests
python -B automation/local.py $RepositoryName $ApprovedInstaller $ApprovedSha256 $PrivateOutput
```

The optional `--archive` reuses a local engine archive only when its hash matches the latest GitHub release. The input digest must come from an independent trusted record, such as a reviewed build lock. A second run checks the existing output and skips an identical build.
