# Security Policy

## Supported versions

iPhoneMirror builds here come from the local `main` branch. Include the exact
build version when reporting a security issue.

| Version | Supported |
|---|---|
| Latest preview | Yes |
| Older previews | No |

## Reporting a vulnerability

Contact the maintainer of your build privately.
Do not open a public issue for vulnerabilities involving:

- unsafe external-driver detection or accidental registry mutation;
- privilege escalation or unsafe file handling;
- memory safety in USB, protocol, decoder or renderer code;
- wireless-host, AirPlay/DLNA, named-pipe or virtual-camera isolation;
- exposure of UDIDs, pairing data, logs, screen content or audio;
- crafted USB/CoreMedia/H.264 data that crashes or compromises the host.

Include the affected version, Windows version, impact, reproduction steps and a
minimal sanitized proof of concept. Do not attach real pairing records or
unredacted USB captures.

Please allow time for investigation and a coordinated fix before public disclosure.
