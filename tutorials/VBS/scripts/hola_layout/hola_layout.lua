import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ---------------------------------------------------------------------------
-- HOLA orthogonal layout demo — the lua twin of hola_layout.vb / .js
--
--   Build a deliberately messy network (grid + chain + star + an isolated ring)
--   with net.addNode / net.addEdge, run the HOLA layout and render it to a PNG.
--
--   The starting positions are computed arithmetically (not randomly), so the
--   layout — and therefore the rendered image — is identical on every engine.
-- ---------------------------------------------------------------------------

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

local g = stdlib.net.create()
local nodeId = 0

-- deterministic "random" scatter points used as the HOLA starting positions
local function startX(i) return ((i * 7919) % 1000) + 0.5 end
local function startY(i) return ((i * 104729) % 1000) + 0.5 end

local function addNode(label)
  stdlib.net.addNode(g, label, startX(nodeId), startY(nodeId))
  nodeId = nodeId + 1
end

-- === 1) grid block: 5 x 4 = 20 nodes ===
local rows, cols = 5, 4
local grid = {}

for r = 0, rows - 1 do
  grid[r] = {}

  for c = 0, cols - 1 do
    local id = "n" .. nodeId

    grid[r][c] = id
    addNode(id)
  end
end

-- row / column adjacency edges
for r = 0, rows - 1 do
  for c = 0, cols - 1 do
    if c + 1 < cols then stdlib.net.addEdge(g, grid[r][c], grid[r][c + 1]) end
    if r + 1 < rows then stdlib.net.addEdge(g, grid[r][c], grid[r + 1][c]) end
  end
end

-- cross-row / cross-column edges, deliberately creating crossings
stdlib.net.addEdge(g, grid[0][0], grid[4][3])
stdlib.net.addEdge(g, grid[0][3], grid[4][0])
stdlib.net.addEdge(g, grid[1][1], grid[3][2])
stdlib.net.addEdge(g, grid[2][0], grid[2][3])

-- === 2) chain structure with 12 nodes; both ends attach to the grid block ===
local chain = {}

for i = 0, 11 do
  chain[i] = "c" .. i
  addNode(chain[i])
end

for i = 0, 10 do
  stdlib.net.addEdge(g, chain[i], chain[i + 1])
end

stdlib.net.addEdge(g, chain[0], grid[0][0])
stdlib.net.addEdge(g, chain[11], grid[4][3])

-- === 3) star structure: 1 hub + 7 leaves ===
local hub = "hub"

addNode(hub)
stdlib.net.addEdge(g, hub, grid[2][1])

for i = 0, 6 do
  local leaf = "leaf" .. i

  addNode(leaf)
  stdlib.net.addEdge(g, hub, leaf)
end

-- === 4) independent 5-node ring component ===
local ring = {"r0", "r1", "r2", "r3", "r4"}

for _, rn in ipairs(ring) do
  addNode(rn)
end

for i = 0, #ring - 1 do
  stdlib.net.addEdge(g, ring[i + 1], ring[(i + 1) % #ring + 1])
end

-- === run the HOLA layout ===
stdlib.net.hola(g)

print(string.format("=== HOLA complex network: %d nodes, %d edges, %d edges with bends ===",
  stdlib.net.nodeCount(g), stdlib.net.edgeCount(g), stdlib.net.bendCount(g)))

-- === render to PNG ===
print("plot: " .. stdlib.net.draw(g, here("HOLA_complex_layout.png"), "1400,1400", true, 8, false, -1, 100))

-- === export the final node coordinates ===
local coordinates = stdlib.net.coordinates(g)

print("csv : " .. stdio.write.csv(coordinates, here("HOLA_node_positions.csv")))

print("[HOLA] complex test done. see ./HOLA_complex_layout.png")
