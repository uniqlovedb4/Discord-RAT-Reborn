# Security Policy

## Reporting an issue

If you find a vulnerability in this repository, or you are a rights holder with a concern about how
it is being used, please open an issue:

https://github.com/uniqlovedb4/Discord-RAT-Reborn/issues

Include what you found, where in the tree it lives, and what you expected instead. A proof of
concept helps but is not required.

## Abuse reports

This project is published for educational and security-research purposes. If you believe a copy of
it is being used against a system you own, open an issue with the domain or repository where you
found it. Reports about third-party deployments are outside the maintainer's control, but they are
still worth recording.

## Scope

In scope:

- Bugs in the payload, the builder or the verification harness that can crash, corrupt data or
  leak credentials beyond what the tool is designed to collect.
- Rate limit handling that can cause a token to be banned.
- Documentation that promises behaviour the code does not implement.

Out of scope:

- Detection signatures, antivirus verdicts or sandbox scores.
- Requests to add capabilities. This project is frozen at the command set described in the README.

## Response

There is no formal SLA. Reports are read in the order they arrive, and a confirmed bug gets a patch
in the next tagged release with a note in `CHANGELOG.md`.
