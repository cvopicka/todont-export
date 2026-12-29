# ToDon't Export

Saves a copy of your Microsoft To Do lists onto your computer, before Microsoft closes
To Do on June 30, 2027.

- **Download only.** It can only read your lists. It never changes or deletes anything in
  Microsoft To Do.
- **Simple.** It asks a few questions in plain language. Pressing Enter picks the suggested answer.
- **Everything you can get.** Lists (including lists shared with you), tasks, steps, notes,
  due dates, repeats and attached files, plus copies you can read, print or open in a spreadsheet.
- **Windows, Mac and Linux.** One program, nothing to install.
  The Mac versions are checked automatically to start on Apple-chip and Intel Macs; if you
  try one, please tell us how the first-time steps went in an [issue](https://github.com/cvopicka/todont-export/issues).

**Website and downloads: <https://todont-export.com>** · [User Guide](docs/USER-GUIDE.md) · [All releases](https://github.com/cvopicka/todont-export/releases/latest)

## For developers

- .NET 10, C#. Build: `dotnet build TodontExport.slnx`. Test: `dotnet test TodontExport.slnx`.
- Make a single-file program: `dotnet publish src/TodontExport.Cli -c Release -r <rid>`
  (`win-x64`, `win-arm64`, `osx-arm64`, `osx-x64`, `linux-x64`, `linux-arm64`).
- Signs in to personal Microsoft accounts with the `Tasks.Read` permission only, and reads
  Microsoft Graph's `/me/todo` with HTTP GET only. `export.json` keeps Graph's own format.

## Privacy, terms and security

- [Privacy](docs/PRIVACY.md): your lists go from Microsoft straight to your computer, and nowhere else.
- [Terms of use](docs/TERMS.md)
- [Security](SECURITY.md): how to report a security problem privately.

ToDon't Export is not made by, affiliated with or endorsed by Microsoft.

## Support

ToDon't Export is a free hobby project. If it helped you and you want to say thanks, you can
[leave a tip on Ko-fi](https://ko-fi.com/cvopicka). It is completely optional: the program is the
same for everyone, and nothing is offered in return.

## License

BSD 3-Clause. See [LICENSE](LICENSE).
