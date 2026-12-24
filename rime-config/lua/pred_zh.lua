-- 中文联想翻译器（lua_translator@*pred_zh）：
-- 当 segment 带 prediction 标签（由 pred_pre.lua 在中文上屏后创建）时给出候选。
-- 候选来源与排序：
--   1) 个人历史（%APPDATA%\RimeImeHud\zh_history.txt，最近 4000 个上屏词）：
--      「前两词 -> 下一词」优先，其次「上一词 -> 下一词」；
--   2) 词库搭配表（lua/pred_extra.txt，tools/build_pred_extra.py 从雾凇词库生成）：
--      用最近上屏的 1~4 个字做前缀查表（先长后短），即考虑前面的输入；
-- 去重后最多 5 个（一页）。没有数据时不产生候选（不弹空窗）。
local LIMIT = 5
local extras = nil
local personal = nil

local function appdata()
  return os.getenv("APPDATA") or ""
end

local function load_extras()
  if extras ~= nil then return extras end
  extras = {}
  pcall(function()
    local f = io.open(appdata() .. "/Rime/lua/pred_extra.txt", "r")
    if not f then return end
    for line in f:lines() do
      local pre, rest = line:match("^([^\t]+)\t(.+)$")
      if pre and rest then
        local list = {}
        for w in rest:gmatch("[^|]+") do list[#list + 1] = w end
        extras[pre] = list
      end
    end
    f:close()
  end)
  return extras
end

local function read_lines(path, max_tail)
  local out = {}
  pcall(function()
    local f = io.open(path, "r")
    if not f then return end
    for line in f:lines() do
      local t = line:match("^%s*(.-)%s*$")
      if t ~= "" then out[#out + 1] = t end
    end
    f:close()
  end)
  if max_tail and #out > max_tail then
    local tail = {}
    for i = #out - max_tail + 1, #out do tail[#tail + 1] = out[i] end
    return tail
  end
  return out
end

-- 把一串「上屏词」序列累加到 bi/tri 统计；"__BRK__" 表示句子边界（重置前两词）
local function add_sequence(lines, mult)
  local p2, p1 = nil, nil
  for i = 1, #lines do
    local w = lines[i]
    if w == "__BRK__" then
      p2, p1 = nil, nil
    else
      if p1 then
        local b = personal.bi[p1]
        if not b then b = {}; personal.bi[p1] = b end
        b[w] = (b[w] or 0) + mult
        if p2 then
          local k = p2 .. "\1" .. p1
          local t = personal.tri[k]
          if not t then t = {}; personal.tri[k] = t end
          t[w] = (t[w] or 0) + mult
        end
      end
      p2, p1 = p1, w
    end
  end
end

local function load_personal()
  if personal ~= nil then return personal end
  personal = { bi = {}, tri = {} }
  -- 现场历史（最近 4000 词）权重 2；导入的语料文件（zh_corpus.txt）权重 1
  add_sequence(read_lines(appdata() .. "/RimeImeHud/zh_history.txt", 4000), 2)
  add_sequence(read_lines(appdata() .. "/RimeImeHud/zh_corpus.txt", 400000), 1)
  return personal
end

local function sorted_keys(counts)
  local arr = {}
  for w, n in pairs(counts) do arr[#arr + 1] = { w = w, n = n } end
  table.sort(arr, function(a, b)
    if a.n ~= b.n then return a.n > b.n end
    return a.w < b.w
  end)
  local out = {}
  for i = 1, #arr do out[i] = arr[i].w end
  return out
end

local function utf8_chars(s)
  local out = {}
  for ch in s:gmatch("[%z\1-\127\194-\244][\128-\191]*") do out[#out + 1] = ch end
  return out
end

local function is_cjk_text(t)
  if not t or t == "" then return false end
  local n = 0
  for ch in t:gmatch("[%z\1-\127\194-\244][\128-\191]*") do
    if not ch:match("^[\228-\233][\128-\191][\128-\191]$") then return false end
    n = n + 1
  end
  return n >= 1 and n <= 6
end

local function add_list(dst, seen, list)
  if not list then return end
  for _, w in ipairs(list) do
    if #dst >= LIMIT then return end
    if w and w ~= "" and not seen[w] and is_cjk_text(w) then
      seen[w] = true
      dst[#dst + 1] = w
    end
  end
end

local function compute(pctx, w1, w2)
  local merged, seen = {}, {}
  local p = load_personal()
  if w2 ~= "" and w1 ~= "" then
    local t = p.tri[w2 .. "\1" .. w1]
    if t then add_list(merged, seen, sorted_keys(t)) end
  end
  if w1 ~= "" then
    local b = p.bi[w1]
    if b then add_list(merged, seen, sorted_keys(b)) end
  end
  local ex = load_extras()
  if pctx ~= "" then
    local chars = utf8_chars(pctx)
    for n = math.min(4, #chars), 1, -1 do
      local pre = table.concat(chars, "", #chars - n + 1, #chars)
      add_list(merged, seen, ex[pre])
    end
  elseif w1 ~= "" then
    add_list(merged, seen, ex[w1])
  end
  return merged
end

local M = {}

function M.init(env)
end

function M.func(input, seg, env)
  local ctx = env.engine.context
  local pred_seg = false
  pcall(function() pred_seg = seg:has_tag("prediction") end)
  if not pred_seg then
    local st, en = -1, -1
    pcall(function() st = seg.start; en = seg._end end)
    if st == 0 and en == 0 and input == "" then
      local active = ""
      pcall(function() active = ctx:get_property("pred_active") or "" end)
      pred_seg = (active == "1")
    end
  end
  if not pred_seg then return end
  local pctx, w1, w2 = "", "", ""
  pcall(function()
    pctx = ctx:get_property("pred_ctx") or ""
    w1 = ctx:get_property("pred_w1") or ""
    w2 = ctx:get_property("pred_w2") or ""
  end)
  local list = compute(pctx, w1, w2)
  for _, w in ipairs(list) do
    local skip = (w == w1)
    local ok, cand = false, nil
    if not skip then
      ok, cand = pcall(Candidate, "prediction", seg.start, seg._end, w, "")
    end
    if ok and cand then
      pcall(function() cand.quality = 50 end)
      yield(cand)
    end
  end
end

return M