# Battlefield models

In Blender, choose File > Import > glTF 2.0 and open `battlefield.glb`.
Save a Blender working copy as needed. Export the complete scene as glTF
Binary (.glb) to replace the runtime asset.

Keep these top-level object names and their child hierarchies:

- Knight, Sword, Spear, Bow, Shield, Hammer, GrapplingHook
- Tile, Boundary
- Heart, Horse, Ring, Reverse, Tp, Bolt, Storm

Keep the fighter's origin at ground level. Equipment shares the fighter's
origin and attaches through the offsets in its mesh hierarchy. Keep the
`Team` material name on player-colored parts. The game tints that material
for each fighter. The tile fits a 1-unit cell, and the boundary runs along
the X axis with a base length of 1 unit.

The models are original low-poly meshes created for KnightFight.
