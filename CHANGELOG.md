# Changelog

All notable changes to this project are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- `NuanceServerClient`: session tokens, transcripts, active conversations, ending a conversation and usage.
- `NuanceConversationClient`: creating, reading, following and abandoning a conversation with a session token.
- `NuanceLiveConversation`: runs a conversation from creation to its end, joining the room when it is admitted.
- `NuanceLiveSession`: the Live event protocol over any room transport, with typed events, tool calls and the
  documented tool result limits.
- `NuanceLabs.Net.LiveKit`: a room connector and transport built on Livekit.Rtc.Dotnet.

[Unreleased]: https://github.com/hurley451/NuanceLabs.Net/commits/main
