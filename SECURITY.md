# Security

## Reporting a problem

Please report security problems **privately**, not in a public issue:
on GitHub, open the **Security** tab of this repository and choose **Report a vulnerability**.

Please include what you found, how to reproduce it, and which version you used
(`todont-export --version`).

## What the program is designed to do

- Ask Microsoft for **read-only** access to To Do (`Tasks.Read`) and nothing else; only read
  requests are ever sent.
- Keep the sign-in pass **in memory only**: never on disk, in logs or in error output.
- Write the saved folder so only the user can open it (on Mac and Linux), and make the readable
  copies inert (no scripts, nothing loaded from the internet).
- Ship downloads with `SHA256SUMS`, built by an automated pipeline from this source code.

Anything that breaks one of these promises is a security problem we want to hear about.
