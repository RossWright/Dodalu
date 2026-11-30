# CRDT + optional WebRTC for multi-user boards

Move board data to a CRDT so concurrent edits merge safely while still syncing through Dropbox/Syncthing. Add optional WebRTC (free STUN + tiny signaling server) for real-time when peers are online; file sync remains the durable backstop.

## Spec

### Problem
Current “share files via Dropbox and deal with lag” treats the board as an opaque blob. Concurrent edits produce conflict copies or lost updates.

### Approach
- Store the board as a CRDT document (Yjs, Automerge, or Loro).
- Each client writes only its own incremental updates.
- File-sync layer (Dropbox, Syncthing, etc.) moves the update files.
- Receiving clients import updates into the local CRDT; merges are automatic and deterministic.
- Permissions and visibility stay in the application layer (CRDT only merges what it receives).

### Real-time path (optional)
- WebRTC data channel for low-latency updates when both peers are online.
- Signaling server only exchanges offers/answers/ICE candidates (tiny WebSocket relay).
- STUN (public servers, free) lets each peer learn its public IP/port so the other can attempt a direct connection.
- TURN only as fallback when direct connection fails; costs ~$0.05–$0.40/GB (usually negligible for CRDT updates).
- File-sync remains the system of record for offline catch-up.

### Cost
- STUN: free (public servers).
- Signaling: free tiers or ~$5/mo VPS.
- TURN: optional, low volume for this use case.
- No always-on cloud required for the core model.

### Migration
One-time conversion of existing Dodalu files into CRDT format. Old clients will not understand the new layout.

### Next step
Implement CRDT storage + file-per-client (or operations-as-files) sync on the current Dropbox-style backbone. Add WebRTC signaling later if real-time feel is needed.