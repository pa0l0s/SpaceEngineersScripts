# Configuration of the server we play on

Server: **[EU] Alehouse PVP Vanilla**

- Address: `5.9.118.202:27021`, no password, 42 player slots.
- Discord: discord.gg/QPkFzUn
- Run by the same team and on the same machine (Germany) as their other server; only the port differs.

This file has two parts: the settings multipliers worked out from what the game shows, and the block limits from the server's rules.

## Multipliers

### Block inventory: 10x

Paweł read these volumes in the game on 2026-12-29. Every block gives the same ratio to the unmodified game, so the server's block inventory multiplier is **10**.

| Block | Grid | On the server | Unmodified game | Ratio |
|---|---|---|---|---|
| Small Cargo Container | small | 1,250 L | 125 L | 10 |
| Medium Cargo Container | small | 33,750 L | 3,375 L | 10 |
| Large Cargo Container | small | 156,250 L | 15,625 L | 10 |
| Small Cargo Container | large | 156,250 L | 15,625 L | 10 |
| Large Cargo Container | large | 4,218,750 L | 421,875 L | 10 |
| Small Hydrogen Tank (item inventory) | large | 7,500 L | 750 L | 10 |

- The unmodified volume of a cargo container is the volume of its box: 0.5 m per cell on a small grid, 2.5 m on a large grid (a 3x3x3 large container is 7.5 m on each side, 421.875 m³). The tank's 750 L is `InventoryMaxVolume` in the game's `CubeBlocks` definitions.
- The tank's 7,500 L is its item inventory, the slot for bottles. It is not the gas capacity. The amount of hydrogen a tank holds was not measured.
- The game showed 4,218,750.08 L for the large container; the .08 is rounding in the game.

### Other multipliers

Paweł gave these on 2026-12-29 as "inventory / assembler / refinery / welder - 10 / 3 / 10 / 3":

| Setting | Value |
|---|---|
| Inventory | 10x |
| Assembler | 3x |
| Refinery | 10x |
| Welder | 3x |
| Grinder | 3x |

- He did not say whether "inventory" is the character's inventory and whether "assembler" is speed or efficiency. For the local test world "Paolo Star dory ALE" they are read as character inventory 10x, assembler speed 3x, refinery speed 10x, welder speed 3x.
- Grinder: Paweł said the same day that it is 3x like the welder, "as far as I know", so it is not a reading from the game.
- Still unknown: assembler efficiency, how much gas a tank holds. Ask Paweł for a reading before a design depends on one of them.

### Camera raycast: 9 km

A camera ray reaches at most 9 km (Paweł, 2027-01-02). Scripts read it from `IMyCameraBlock.RaycastDistanceLimit` (below 0 = no limit) and do not write the number in: a longer ray does not go off at all.

### Use in scripts

These numbers are for planning a design (how much cargo a ship carries, how many containers it needs). A script must not have them written in: it reads `MaxVolume` and the other values from the blocks, as the rule "No hard-coded game values" in `CLAUDE.md` says, because the admins can change the settings.

## Server rules

From the messages the server writes in the chat (screenshot by Paweł, 2026-12-31).

| Rule | Value |
|---|---|
| Programmable blocks, normal players | 0.3 ms on average |
| Programmable blocks, Patreons | 1.0 ms on average |
| Automatic restart | every 4 hours: midnight, 4 AM, 8 AM, noon, 4 PM and 8 PM UK time |
| Restart by vote | `!vote restart`; the server restarts when more than 51 % answer `!yes` |
| Clean-up of grids | a grid without power and with less than 20 blocks is deleted as soon as no player is within radius, even if it has a beacon |

- The message does not say whether 0.3 ms is for one block or for all blocks of a player, nor over what time the average is taken. How the limiter seems to work: `src/Modules/Load.cs` and the rule "Server load" in `CLAUDE.md`.
- A block over the limit is damaged ("has overheated due to excessive usage").
- A drone or a probe must keep power and have at least 20 blocks, or it is gone when the player leaves.
- A ship should be docked or stopped before a restart hour.

## Block limits

The numbers below were given by Paweł on 2026-12-28, copied from the server's "PvP VANILLA" rules. The server admins can change them, so ask Paweł for a fresh list when a design gets close to a limit.

The rules do not say whether a block limit counts per player, per faction or per grid. Ask Paweł before a design depends on it.

### How to use the limits

- Check a design against these numbers before proposing a ship, a drone fleet or a base layout.
- Blocks that are not in the tables have no limit listed here. That does not prove they are unlimited (the list has no line for programmable blocks, for example).
- The names are the server's own. "DLC" and "Warfare 2" lines are the DLC variants of the same block and have their own limit.

### Total

| Limit | Value |
|---|---|
| Total PCU | 75,000 |

### Weapons

| Block | Limit |
|---|---|
| AutoCannon Turret | 24 |
| Autocannon | 24 |
| Gatling Gun | 24 |
| Gatling Gun Warfare 2 | 24 |
| Gatling Turret | 24 |
| Gatling Turret DLC | 24 |
| Interior Turret | 24 |
| Artillery Turret | 24 |
| Artillery Gun | 12 |
| Assault Gun | 24 |
| Assault Turret | 24 |
| Rocket Turret | 24 |
| Rocket Turret DLC | 24 |
| Railgun | 12 |
| Rocket Launcher | 12 |
| Rocket Launcher Warfare 2 | 12 |
| Torpedo Launcher | 12 |
| Flair Launcher | 12 |
| Inset Flair Launcher | 12 |

### Production

| Block | Limit |
|---|---|
| Assembler | 8 |
| Industrial Assembler | 8 |
| Prototech Assembler | 8 |
| Refinery | 8 |
| Industrial Refinery | 8 |
| Prototech Refinery | 8 |

### Tools

| Block | Limit |
|---|---|
| Drill | 9 |
| Drill DLC | 9 |
| Prototech Drill | 6 |
| Grinder | 9 |
| Grinder DLC | 9 |
| Welder | 9 |
| Welder DLC | 9 |

### Mechanical

| Block | Limit |
|---|---|
| Rotor | 12 |
| Advanced Rotor | 6 |
| Hinge | 6 |
| Piston | 6 |
| Piston DLC | 6 |

### Gravity drive

| Block | Limit |
|---|---|
| Gravity Generator | 12 |
| Spherical Gravity Generator | 8 |
| Virtual Mass | 90 |
| Space Ball | 20 |

### Hydrogen and power

| Block | Limit |
|---|---|
| Hydrogen Engine | 8 |
| Hydrogen Engine DLC | 8 |
| Hydrogen Tank | 10 |
| Industrial Hydrogen Tank | 10 |
| Small Hydrogen Tank | 20 |
| Oxygen Generator | 12 |
| Oxygen Generator Lab | 12 |

### Misc

| Block | Limit |
|---|---|
| Cryo Chamber and Beds | 5 in total |
| Safe Zone | 2 |
| Safe Zone DLC | 1 |
| Service Terminal | 1 |
