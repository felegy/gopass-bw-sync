# gopass-bw-sync

Mirrors folders of a [gopass](https://github.com/gopasspw/gopass) store into Bitwarden (or Vaultwarden) folders, **one way**.
gopass is the source of truth; the Bitwarden folder is a read-only copy, for example to have the entries on the phone.
Edits made in Bitwarden to a mirrored item are overwritten at the next run.

One Native AOT binary per platform (Linux, macOS, Windows; x64 and arm64), no .NET runtime needed. It does no crypto of its
own: it calls the `gopass` and the official `bw` CLI.

## Usage

```sh
export BW_SESSION="$(bw unlock --raw)"
gopass sync                     # if the store has a git remote: the sync reads entries with --nosync
gopass-bw-sync                  # dry run: prints what would change, writes nothing
gopass-bw-sync --apply          # makes the changes
```

```
dev/ -> Bitwarden folder "gopass/dev"
  + create  app/db
  ~ update  api  (password, fields)
  - delete  old  (to the trash)
  = unchanged: 12
  ! 1 item(s) in the folder are not mirrors of gopass; left alone
```

Exit codes: `0` done (or dry run), `1` error, `2` bad arguments or config, `130` cancelled.
The config: [`config.example.yaml`](config.example.yaml).

## How an entry is mapped

A gopass entry in the usual layout becomes a Bitwarden login item:

```
p4ssw0rd                          -> password
username: alice                   -> username        (fields.username)
url: https://app.example.invalid  -> URI             (fields.url, every match)
otp: otpauth://totp/...           -> TOTP            (fields.totp)
api_key: abc                      -> hidden field    (fields.hidden)
port: 5432                        -> text field
free text after the key: value    -> notes
lines
```

The item's name is the path below the source (`dev/app/db` -> `app/db`). Every mirror carries a text field `gopass-path`
with the full gopass path: only items with it are updated or deleted. Other items in the folder are left alone.

Not mirrored: attachments, passkeys, and Bitwarden item types other than login. Organization collections are not supported
(personal vault folders only).

## Safety

- Dry run by default. `--apply` writes.
- Secrets go to `bw` only base64 encoded on stdin (as `bw encode | bw create` does), never as command line arguments, which
  every local user can read. The output names items and changed parts, never values.
- With `bitwarden.server` set, it stops when `bw` is logged in to another server.
- If a mapping's gopass folder is empty but the Bitwarden folder has mirrors, it refuses to delete them all (a wrong path or an
  unmounted store is more likely than a deliberate wipe). `--allow-empty` overrides it.
- Deletion moves items to the Bitwarden trash, where they stay 30 days. `onDelete: keep` only warns.
- Each entry is decrypted once per run. With a YubiKey that requires a touch for decryption, that is one touch per entry.
- It runs when you start it: it needs the unlocked `bw` session and your gpg key. Running it from a timer means keeping both
  unlocked, which weakens what they protect.

## Development

Requirements: exactly the .NET SDK in [`global.json`](global.json), and for the AOT publish `clang` (Linux: also `zlib1g-dev`)
or on macOS the Xcode command line tools, on Windows the Visual Studio C++ build tools.

```sh
dotnet build -c Release
dotnet test -c Release --no-build
dotnet publish src/GopassBwSync -c Release -r linux-x64 -o out/
```

Native AOT does not cross-compile between operating systems: CI builds each platform on its own runner
([`.github/workflows/ci.yml`](.github/workflows/ci.yml)). The tests fake both CLIs, so they need neither gopass nor a vault.

YAML is read with YamlDotNet's static generator (`YamlContext` in `src/GopassBwSync/Config/SyncConfig.cs`): a new config class
needs `[YamlSerializable]`. Bitwarden JSON is handled as `JsonNode`, so edits keep the properties this tool does not know.
Warnings are errors, including the trim and AOT analyzers.

## License

MIT, see [LICENSE](LICENSE).
