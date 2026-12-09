# HKMP Steam P2P fork: changes

This is an unofficial fork of [HKMP](https://github.com/Extremelyd1/HKMP) by Extremelyd1 and contributors,
based on HKMP v3.0.0 (master). It is distributed under the same license, the
[GNU LGPL 2.1](LICENSE). All original copyright notices are kept; files changed or added in this fork carry a
notice in their first line.

Changes made in 2026-12:

## Steam P2P networking
- New address format `steam:<SteamID64>`: players connect through Steam (NAT traversal and relay), no port
  forwarding or public IP needed. UDP addresses keep working as before.
- Uses the legacy `ISteamNetworking` API (`SendP2PPacket`), because Hollow Knight 1.5.78 ships an old
  Steamworks.NET without `SteamNetworkingMessages`.
- The raw transport is abstracted (`IServerChannel`, `ClientDatagramTransport`, `PeerId`), so the server listens on
  UDP and Steam at the same time and DTLS runs on top of either.
- DTLS handshake timeout of 30 s for Steam (relay setup can take several seconds).
- When hosting, the host's Steam address is copied to the clipboard.
- Ban command accepts `steam:<id>` addresses.

## Bug fix: concurrent DTLS handshakes
- Upstream `DtlsServer` accepted one handshake at a time with a shared transport, so two clients connecting at the
  same moment (e.g. the host's own client and a remote player) corrupted each other's handshake
  (`decrypt_error(51)`). Each peer now gets its own transport, TLS server and thread; key and certificate are
  loaded once.

## Co-op features (server settings, also in the in-game menu)
- **Enemy Scaling** / **Enemy Scaling Strength**: with N players standing in the scene, enemy effective HP is
  multiplied by N^1.5 and enemy damage to players by N^0.5 (Lanchester's square law: equal odds compared to solo).
  HP is scaled by dividing incoming damage, so boss phase thresholds stay at the same relative point.
- **Last Hitter Aggro**: enemies simulated by the scene host target the player that hit them last.
- **Spectate On Boss Death**: a player who dies during a boss fight while a teammate is standing becomes an
  invisible spectator following the teammate; revived with half health when the boss is defeated, or dies normally
  when everyone is down.

## Other
- Russian translation of the HKMP settings menus when the game language is Russian.

## Building
Game and Modding API binaries are not included and must not be committed. Copy
`HKMP/LocalBuildProperties_example.props` to `HKMP/LocalBuildProperties.props` and point `References` to the
`hollow_knight_Data/Managed` folder of Hollow Knight 1.5.78 (Steam beta branch `1.5.78.11833`) with the Modding API
installed.
