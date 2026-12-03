# Enhanced chests (Alice milestone D / M4) - dropped

Decided by Rohan on 2026-10-11 (relayed through the Alice session): **never**. Nothing is built, nothing is prepared on the server: no per-chest size
(`ContainerSpec`), no relay veto for `RPC_RequestOpen` / `RPC_RequestStack` / `RPC_RequestTakeAll`, no ownership pin, no `AliceLinkEnhancedChests` setting.
Alice stops at what the server already does for chests: the grown rows (section 5), the vacuum cooperation and per-chest settings (section 20), crafting and
building from chests.

Kept here only so the idea is not proposed again without its price. A vanilla client that becomes the owner of a chest wider than its prefab loads it into the
prefab's grid, drops the extra columns in memory, and writes that clamped copy back the next time it changes the chest (`Container.OnContainerChanged` ->
`Save`, 1.0.17 `Container.cs:462-477`). Opening (`RPC_RequestOpen`), "Stack all" (`RPC_RequestStack`) and "Take all" (`RPC_RequestTakeAll`) each hand a vanilla
requester the ownership (`Container.cs:310-460`), so a wider chest could only be made safe by refusing those three RPCs for every non-Alice player and pinning
the chest's ownership against the server's own hand-over to nearby peers. That is the one Alice feature whose failure mode is item loss.
