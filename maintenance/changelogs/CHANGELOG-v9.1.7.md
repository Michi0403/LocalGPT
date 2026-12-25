# LocalGPT 9.1.7 · Tentative Tapir

**In development.**

- Added an optional stable DNS name to private HTTPS setup and the pairing QR codes. The host checks the name against the selected local address and the certificate.
- The private listener follows a new lease on the approved adapter and subnet without restarting LocalGPT. With a fixed IP it waits for the original address to return.
- Existing certificates, system trust, pairing permissions and session expiry remain unchanged. The handbook covers DHCP reservations, local DNS, VPN and migration from IP-only certificates.
