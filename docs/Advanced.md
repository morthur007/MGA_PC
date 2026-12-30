[MGA_PC](../README.md) · [Português brasileiro](pt-BR/Advanced.md)

# Advanced settings

## Coverage and CPU

The default progressive search starts with a fixed group, then mixes new sequences, deeper attempts, retries and eligible maneuvers. There is no wall-clock cutoff. Four flybys in a large planet pack can take a long time. For a timed run, turn off progressive search and set milliseconds. Ordered searches and the direct departure map use their own budgets.

Automatic aims for 75% of available logical processors and reserves two when possible. Economy uses 25%, Balanced 50%, Performance leaves two free, Maximum uses all, and Custom is clamped to availability. All modes use at least one. If physics stutters, reduce threads or try lower priority before repeating the search.

## Geometry and effort

- Two flybys and multiple seeds are the starting settings. Disable extra exploration for a lighter first pass. An ordered list constrains the sequence. Choose distinct neighboring bodies except for one supported repeated flyby pair.
- A 1:1 return meets the planet again after about one planetary year. A 2:1 return takes about two. The encounters are separate. Allow enough projected encounters for every flyby, the destination and any braking moon.
- Deep space maneuvers (DSM) are off initially. Conventional routes can use a maneuver per leg. Progressive resonant routes can use one before the return, inside it or after it. The internal burn can change the orbital energy. The ordered ballistic return has no DSM. Compare the total and the extra node.
- The departure window controls when a mission can start. Maximum flight time limits the journey. Day length follows the game calendar. Leave both automatic until you have a mission deadline. Check safety margins in km.
- Free inclination leaves the arrival plane unconstrained. For an equatorial, polar or custom target choose the direction. Arrival geometry may restrict the attainable angle. Compare the proposed correction or capture cost. A lunar option may require switching to direct capture.
