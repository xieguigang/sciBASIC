local result = {}

local a = 7
local b = 3
result.integer = a + b
result.float = a / 2
result.power = 2 ^ 3
result.floor = math.floor(7.9)
result.stringValue = string.upper("lua") .. ":" .. string.format("%d", 42)
result.byteLength = #"hello"

local total = 0
local function counter(step)
  total = total + step
  return total
end
result.closure1 = counter(2)
result.closure2 = counter(5)

local values = { 10, 20, 30, name = "table" }
table.insert(values, 40)
result.tableLength = #values
result.tableSum = values[1] + values[3] + values[4]
result.concat = table.concat({ "a", "b", "c" }, "-")

local base = { x = 1 }
setmetatable(base, {
  __add = function(left, right)
    return { x = left.x + right.x }
  end
})
local combined = base + { x = 4 }
result.metatable = combined.x

local co = coroutine.create(function(first)
  local second = coroutine.yield(first + 1)
  return second * 2
end)
local okFirst, first = coroutine.resume(co, 10)
local okSecond, doubled = coroutine.resume(co, 6)
result.coroutine = okFirst and okSecond and first == 11 and doubled == 12

local caught, message = pcall(function() error("boom") end)
result.pcall = (not caught) and message == "boom"

result.utf8Length = utf8.len("héllo")

local unsorted = { 3, 1, 2 }
table.sort(unsorted)
result.sorted = table.concat(unsorted, ",")

return result
