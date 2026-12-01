# Security policy

## Supported versions

| Version | Supported |
| --- | --- |
| 2026.3 | Yes |

The repository tracks one YouTrack version at a time. Older spec versions are removed rather than
backported.

## Reporting a vulnerability

Do **not** open a public issue for a security problem. Use the repository's **Security** tab and
choose **Report a vulnerability** to send a private advisory to the maintainers. If private
reporting is unavailable, open an issue that asks a maintainer to contact you and include no
details until a private channel exists.

Please include the affected version, the call sequence, and the impact you observed. You will get
an acknowledgement, and a fix and disclosure timeline once the report is triaged.

## What counts as a security issue here

* A token or other credential leaking into a request URL, log, exception message or generated file.
* A request sent to a host other than the configured base address, including through a redirect or
  a malformed relative path.
* Injection through path or query values that escapes the intended route.
* Deserialization behaviour that executes or resolves unintended types.

## Handling credentials

The client reads the token you pass to it and puts it in the `Authorization: Bearer` header; it
never writes the token to disk. Keep tokens out of source control, command history in shared
shells, and issue reports. Use a permanent token scoped to the minimum permissions your integration
needs, and revoke it if it may have been exposed.

`samples/YouTrack.DotNet.Sample/` reads `YOUTRACK_TOKEN` and `YOUTRACK_URL` from the environment;
those values are not read from, or written to, the repository.