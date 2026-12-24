-- 中文联想翻译器（lua_translator@*pred_zh）：
-- 当 segment 带 prediction 标签（由 pred_pre.lua 在中文上屏后创建）时给出候选。
-- 候选来源与排序（最多 5 个、去重、只中文）：
--   1) 个人历史（%APPDATA%\RimeImeHud\zh_history.txt，最近 4000 个上屏词，权重 2）：
--      「前两词 -> 下一词」优先于「上一词 -> 下一词」；
--   2) 句子上下文：
--      a. 现场历史（zh_history.txt）里最近 3~6 个字 -> 下一词（内存统计，权重 2）
--      b. 导入语料统计 %APPDATA%\RimeImeHud\zh_ctx.txt（tools/import_corpus.py 生成，3~6 字前缀）
--   3) 词库搭配表（lua/pred_extra.txt，tools/build_pred_extra.py 生成）：最近 1~4 字前缀
local LIMIT = 5
local extras = nil
local ctxmap = nil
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

local function load_ctx()
  if ctxmap ~= nil then return ctxmap end
  ctxmap = {}
  pcall(function()
    local f = io.open(appdata() .. "/RimeImeHud/zh_ctx.txt", "r")
    if not f then return end
    for line in f:lines() do
      local pre, rest = line:match("^([^\t]+)\t(.+)$")
      if pre and rest then
        local list = {}
        for w in rest:gmatch("[^|]+") do list[#list + 1] = w end
        ctxmap[pre] = list
      end
    end
    f:close()
  end)
  return ctxmap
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

local function utf8_len(s)
  local n = 0
  for _ in s:gmatch("[%z\1-\127\194-\244][\128-\191]*") do n = n + 1 end
  return n
end

local function utf8_suffix(s, n)
  local chars = {}
  for ch in s:gmatch("[%z\1-\127\194-\244][\128-\191]*") do chars[#chars + 1] = ch end
  local len = #chars
  if len <= n then return table.concat(chars) end
  return table.concat(chars, "", len - n + 1, len)
end

-- 把一串「上屏词」序列累加到 bi/tri 统计；"__BRK__" 表示句子边界（重置上下文）
-- with_ctx=true 时同时统计「最近 3~6 个字 -> 下一词」的上下文表
local function add_sequence(lines, mult, with_ctx)
  local p2, p1 = nil, nil
  local buf = ""
  for i = 1, #lines do
    local w = lines[i]
    if w == "__BRK__" then
      p2, p1 = nil, nil
      buf = ""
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
      if with_ctx and buf ~= "" then
        local bl = utf8_len(buf)
        for L = 3, math.min(6, bl) do
          local key = utf8_suffix(buf, L)
          local t = personal.ctx[key]
          if not t then t = {}; personal.ctx[key] = t end
          t[w] = (t[w] or 0) + mult
        end
      end
      -- 滚动保留最近 6 个字
      local combined = buf .. w
      while utf8_len(combined) > 6 do
        combined = combined:gsub("^[%z\1-\127\194-\244][\128-\191]*", "", 1)
      end
      buf = combined
      p2, p1 = p1, w
    end
  end
end

local function load_personal()
  if personal ~= nil then return personal end
  personal = { bi = {}, tri = {}, ctx = {} }
  -- 只有实时上屏历史进入 personal 统计；导入语料只通过 zh_ctx.txt（3~6 字上下文）参与，
  -- 避免语料里的日志/草稿把「上一词 -> 下一词」刷偏
  add_sequence(read_lines(appdata() .. "/RimeImeHud/zh_history.txt", 4000), 2, true)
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
  -- 1) 个人历史：前两词 -> 下一词，再上一词 -> 下一词
  if w2 ~= "" and w1 ~= "" then
    local t = p.tri[w2 .. "\1" .. w1]
    if t then add_list(merged, seen, sorted_keys(t)) end
  end
  if w1 ~= "" then
    local b = p.bi[w1]
    if b then add_list(merged, seen, sorted_keys(b)) end
  end
  -- 2) 句子上下文：用最近 3~6 个字查表（先长后短；现场历史优先，其次导入语料）
  local chars = utf8_chars(pctx)
  local cm = nil
  if #chars >= 3 then
    cm = load_ctx()
    for n = math.min(6, #chars), 3, -1 do
      local pre = table.concat(chars, "", #chars - n + 1, #chars)
      local t = p.ctx[pre]
      if t then add_list(merged, seen, sorted_keys(t)) end
      add_list(merged, seen, cm[pre])
    end
  end
  -- 3) 词库搭配：最近 1~4 个字做前缀
  local ex = load_extras()
  for n = math.min(4, #chars), 1, -1 do
    local pre = table.concat(chars, "", #chars - n + 1, #chars)
    add_list(merged, seen, ex[pre])
  end
  if #chars == 0 and w1 ~= "" then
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