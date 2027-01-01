# NetChaos

A bad network on one PC, for the test harness. Guests dial NetChaos instead of the host; it passes
the packets on and delays, loses, doubles, reorders or blocks them on the way. UDP only, 127.0.0.1
only: it takes port numbers, never an address.

    .\scripts\run-autotest.ps1 -Scenario coop-move-smoke -Chaos wan-200      # a name from profiles\ or a .json file
    dotnet run --project tools/NetChaos/Tests                                # tests (100 free UDP ports from 18000 on)

The harness builds and starts it as
`NetChaos.dll --listen <port> --target <host port> --control <port> --profile <file> --log <file>`.
It runs until its process is stopped. If it cannot start, the reason is in the log file.

## Profile

    {
      "seed": 1,
      "base": { "delayMs": 50, "lossPct": 1, "toGuest": { "bandwidthKbps": 256 } },
      "rules": [
        { "on": "purchase", "action": { "dropoutMs": 3000 } },
        { "atMs": 20000, "action": { "set": { "lossPct": 20 }, "forMs": 5000 } }
      ]
    }

Everything is optional; a misspelled name is an error.

| Setting | Meaning |
|---|---|
| `delayMs` | Added in EACH direction, so the round trip grows by twice as much |
| `jitterMs` | The delay varies by up to this much, up or down. Packets stay in order |
| `lossPct`, `dupPct` | Share of packets lost, or delivered twice |
| `reorderPct` | Share of packets held 30-100 ms longer, so later ones overtake them |
| `bandwidthKbps` | Limit per guest and direction, 0 = none. Up to 500 ms of traffic waits, the rest is dropped |
| `toHost`, `toGuest` | The same settings for one direction only |

Rules:
- `on` waits for a moment the game reports: `mid-load`, `boss-start`, `purchase`, `death`, `round-end`,
  `scene-loaded`, `cutscene-start`. `atMs` counts from the first guest packet.
- `dropoutMs` blocks everything, for all guests and both directions. `set` changes settings, for `forMs`
  or for good.
- Each rule fires once. Moments reported before a guest has connected are ignored.

## Control port

One text datagram each: `moment <name>`, or `set <profile json>`, which replaces the profile, ends running
faults and arms its rules again.

## Log and replay

The log has the profile and one line per packet, moment and fault, for example
`5120.4 link1 toHost #212 84b deliver +51.2`. A guest that reconnects counts as a new link.
What happens to a packet depends only on the seed, link, direction, packet number, time and rules. To repeat
a run, use the same profile again; the game never sends exactly the same packets, so expect the same kind
of trouble at the same places, not a perfect copy.
