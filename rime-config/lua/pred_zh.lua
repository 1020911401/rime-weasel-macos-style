-- 中文联想翻译器（lua_translator@*pred_zh）：
-- 当 segment 带 prediction 标签（由 pred_pre.lua 在中文上屏后创建）时给出候选。
-- 候选来源统一打分后排序（本地离线 n-gram 重排，不联网）：
--   * 个人历史（zh_history.txt，最近 4000 词，权重高）：前 3 词/前 2 词/上一词->下一词、最近 3~12 字->下一词
--   * 导入语料（tools/import_corpus.py 生成）：zh_ctx.txt（3~12 字上下文）、zh_bi.txt（词级 bigram）、
--     zh_tri.txt（词级 trigram）、zh_uni.txt（词频）
--   * 词库搭配（lua/pred_extra.txt，tools/build_pred_extra.py 生成）：1~4 字前缀，按排序位置给分
local LIMIT = 5
local CTX_MAX = 12 -- 上下文最长字数，必须与 tools/import_corpus.py 的 MAX_CTX 一致
local extras, ctxmap, uni, bimap, trimap, personal = nil, nil, nil, nil, nil, nil

local function appdata()
  return os.getenv("APPDATA") or ""
end

local function split_pairs(rest)
  -- "w=3|w2=2" -> { {w=..., n=...}, ... }（没有 =n 的按 1 计）
  local out = {}
  for item in rest:gmatch("[^|]+") do
    local w, n = item:match("^([^=]+)=(%d+)$")
    if w then out[#out + 1] = { w = w, n = tonumber(n) or 1 }
    elseif item ~= "" then out[#out + 1] = { w = item, n = 1 } end
  end
  return out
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
      if pre and rest then ctxmap[pre] = split_pairs(rest) end
    end
    f:close()
  end)
  return ctxmap
end

local function load_uni_bi()
  if uni ~= nil then return end
  uni = {}
  bimap = {}
  trimap = {}
  pcall(function()
    local f = io.open(appdata() .. "/RimeImeHud/zh_uni.txt", "r")
    if f then
      for line in f:lines() do
        local w, n = line:match("^([^\t]+)\t(%d+)$")
        if w then uni[w] = tonumber(n) end
      end
      f:close()
    end
  end)
  pcall(function()
    local f = io.open(appdata() .. "/RimeImeHud/zh_bi.txt", "r")
    if f then
      for line in f:lines() do
        local a, b, n = line:match("^([^\t]+)\t([^\t]+)\t(%d+)$")
        if a then bimap[a .. "\1" .. b] = tonumber(n) end
      end
      f:close()
    end
  end)
  pcall(function()
    local f = io.open(appdata() .. "/RimeImeHud/zh_tri.txt", "r")
    if f then
      for line in f:lines() do
        local a, b, cc, n = line:match("^([^\t]+)\t([^\t]+)\t([^\t]+)\t(%d+)$")
        if a then trimap[a .. "\1" .. b .. "\1" .. cc] = tonumber(n) end
      end
      f:close()
    end
  end)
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

-- 把一串「上屏词」序列累加到 personal 统计；"__BRK__" 表示句子边界（重置上下文）
local function add_sequence(lines, mult, with_ctx)
  local p3, p2, p1 = nil, nil, nil
  local buf = ""
  for i = 1, #lines do
    local w = lines[i]
    if w == "__BRK__" then
      p3, p2, p1 = nil, nil, nil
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
          if p3 then
            local k3 = p3 .. "\1" .. p2 .. "\1" .. p1
            local t3 = personal.quad[k3]
            if not t3 then t3 = {}; personal.quad[k3] = t3 end
            t3[w] = (t3[w] or 0) + mult
          end
        end
      end
      if with_ctx and buf ~= "" then
        local bl = utf8_len(buf)
        for L = 3, math.min(CTX_MAX, bl) do
          local key = utf8_suffix(buf, L)
          local t = personal.ctx[key]
          if not t then t = {}; personal.ctx[key] = t end
          t[w] = (t[w] or 0) + mult
        end
      end
      local combined = buf .. w
      while utf8_len(combined) > CTX_MAX do
        combined = combined:gsub("^[%z\1-\127\194-\244][\128-\191]*", "", 1)
      end
      buf = combined
      p3, p2, p1 = p2, p1, w
    end
  end
end

local function load_personal()
  if personal ~= nil then return personal end
  personal = { bi = {}, tri = {}, quad = {}, ctx = {} }
  -- 只有实时上屏历史进入 personal 统计；导入语料通过 zh_ctx / zh_bi / zh_uni 参与打分
  add_sequence(read_lines(appdata() .. "/RimeImeHud/zh_history.txt", 4000), 2, true)
  return personal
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

local function log1p(x)
  if x < 0 then x = 0 end
  return math.log(x + 1)
end

local pymap = nil
local function load_py()
  if pymap ~= nil then return pymap end
  pymap = {}
  pcall(function()
    local f = io.open(appdata() .. "/Rime/lua/pinyin_map.txt", "r")
    if not f then return end
    for line in f:lines() do
      local py, rest = line:match("^([a-z]+)\t(.+)$")
      if py and rest then
        local list = {}
        for w in rest:gmatch("[^|]+") do list[#list + 1] = w end
        pymap[py] = list
      end
    end
    f:close()
  end)
  return pymap
end

-- 键盘相邻键（用来猜按错的键）
local KEYNBR = {}
do
  local rows = { "qwertyuiop", "asdfghjkl", "zxcvbnm" }
  for _, row in ipairs(rows) do
    for i = 1, #row do
      local ch = row:sub(i, i)
      local t = KEYNBR[ch] or ""
      if i > 1 then t = t .. row:sub(i - 1, i - 1) end
      if i < #row then t = t .. row:sub(i + 1, i + 1) end
      KEYNBR[ch] = t
    end
  end
end

-- 中文拼音打错的容错：多打/漏打一个字母（删一个）、相邻字母颠倒、按到相邻键 → 查 pinyin_map 找回正确词
local function typo_candidates(input)
  if #input < 4 or not input:match("^[a-z]+$") then return {} end
  local m = load_py()
  if m[input] then return {} end -- 拼写本身是某个词的拼音，不插手
  local seen, out = {}, {}
  local function try(k)
    local list = m[k]
    if not list then return end
    for _, w in ipairs(list) do
      if #out >= 8 then return end
      if not seen[w] then
        seen[w] = true
        out[#out + 1] = w
      end
    end
  end
  -- 1) 相邻字母颠倒（最常见：jintian 打成 jitnian）
  for i = 1, #input - 1 do
    local a, b = input:sub(i, i), input:sub(i + 1, i + 1)
    if a ~= b then
      try(input:sub(1, i - 1) .. b .. a .. input:sub(i + 2))
    end
  end
  -- 2) 删一个字母（多打/漏打：jintiann / fukejianch）
  for i = 1, #input do
    try(input:sub(1, i - 1) .. input:sub(i + 1))
  end
  -- 3) 按到相邻键
  for i = 1, #input do
    local ch = input:sub(i, i)
    local nbs = KEYNBR[ch]
    if nbs then
      for k = 1, #nbs do
        try(input:sub(1, i - 1) .. nbs:sub(k, k) .. input:sub(i + 1))
      end
    end
  end
  return out
end

local function compute(pctx, w1, w2, w3)
  local p = load_personal()
  local chars = utf8_chars(pctx)
  local scores = {}
  local function add(w, s)
    if not w or w == "" or not is_cjk_text(w) then return end
    local cur = scores[w]
    if not cur or s > cur then scores[w] = s end
  end
  -- 1) 个人历史（同一个 candidate 取各来源里最高的分，避免重复叠加）
  -- 个人历史每次上屏 +2（mult=2）：同一条搭配至少出现 2 次（n>=4）才算可靠；
  -- 只出现 1 次的多半是随手输入/临时词序（例如打问题时连着打了「今天」「其他」），
  -- 给一个小分，不许它压过通用词频和常见搭配。
  local function ok(n) return n >= 4 end
  if w3 ~= "" and w2 ~= "" and w1 ~= "" then
    local q = p.quad[w3 .. "\1" .. w2 .. "\1" .. w1]
    if q then
      for w, n in pairs(q) do
        if ok(n) then add(w, 9 + 2 * log1p(n)) else add(w, 3.5) end
      end
    end
  end
  if w2 ~= "" and w1 ~= "" then
    local t = p.tri[w2 .. "\1" .. w1]
    if t then
      for w, n in pairs(t) do
        if ok(n) then add(w, 8 + 2 * log1p(n)) else add(w, 3.2) end
      end
    end
  end
  if w1 ~= "" then
    local b = p.bi[w1]
    if b then
      for w, n in pairs(b) do
        if ok(n) then add(w, 5 + 1.5 * log1p(n)) else add(w, 2.2) end
      end
    end
  end
  if #chars >= 3 then
    for n = math.min(CTX_MAX, #chars), 3, -1 do
      local pre = table.concat(chars, "", #chars - n + 1, #chars)
      local t = p.ctx[pre]
      if t then
        for w, c in pairs(t) do
          if ok(c) then
            add(w, 5 + 1.3 * log1p(c) + 0.9 * (n - 3))
          else
            add(w, 3.0 + 0.9 * (n - 3)) -- 单次出现的上下文：长上下文仍可用，短上下文让位给语料
          end
        end
      end
    end
  end
  -- 2) 导入语料的字级上下文（3~12 字，越长越可信）
  local cm = load_ctx()
  if #chars >= 3 then
    for n = math.min(CTX_MAX, #chars), 3, -1 do
      local pre = table.concat(chars, "", #chars - n + 1, #chars)
      local list = cm[pre]
      if list then
        for _, it in ipairs(list) do add(it.w, 4 + 1.2 * log1p(it.n) + 0.8 * (n - 3)) end
      end
    end
  end
  -- 3) 词库搭配（2~4 字前缀，按前缀长度和排序位置给分；单字前缀太散，除非没有更长上下文）
  local ex = load_extras()
  local min_n = 2
  if #chars < 2 then
    local list = ex[w1 ~= "" and w1 or pctx]
    if list then
      for i, w in ipairs(list) do add(w, 0.8 + 0.3 * (#list + 1 - i)) end
    end
  else
    for n = math.min(4, #chars), min_n, -1 do
      local pre = table.concat(chars, "", #chars - n + 1, #chars)
      local list = ex[pre]
      if list then
        for i, w in ipairs(list) do add(w, 1 + 0.35 * (#list + 1 - i) + 0.7 * (n - 2)) end
      end
    end
  end
  -- 4) 词级 bigram + 词频（对所有候选统一加分）
  load_uni_bi()
  local out = {}
  for w, s in pairs(scores) do
    if w == w1 then
      -- 不推荐和上一个词完全相同的词
    else
      if w1 ~= "" then
        local bn = bimap[w1 .. "\1" .. w]
        if bn then s = s + 1.5 + 1.0 * log1p(bn) end
      end
      if w2 ~= "" and w1 ~= "" then
        local tn = trimap[w2 .. "\1" .. w1 .. "\1" .. w]
        if tn then s = s + 2.0 + 1.2 * log1p(tn) end
      end
      local un = uni[w]
      if un then s = s + 0.25 * log1p(un) end
      out[#out + 1] = { w = w, s = s }
    end
  end
  table.sort(out, function(a, b)
    if a.s ~= b.s then return a.s > b.s end
    return a.w < b.w
  end)
  local res = {}
  for i = 1, math.min(LIMIT, #out) do res[i] = out[i].w end
  return res
end

local M = {}

function M.init(env)
  -- 启动时预热，避免第一次联想卡顿
  pcall(function()
    load_extras()
    load_ctx()
    load_uni_bi()
    load_personal()
    load_py()
  end)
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
  if not pred_seg then
    -- 普通输入：中文拼音拼写容错（打错了也能出正确词，排在最前）
    local full = ctx.input
    if seg.start == 0 and seg._end == #full then
      local list = typo_candidates(full)
      for i = 1, math.min(5, #list) do
        local ok, cand = pcall(Candidate, "typo", seg.start, seg._end, list[i], "")
        if ok and cand then
          pcall(function() cand.quality = 80 end)
          yield(cand)
        end
      end
    end
    return
  end
  local pctx, w1, w2, w3 = "", "", "", ""
  pcall(function()
    pctx = ctx:get_property("pred_ctx") or ""
    w1 = ctx:get_property("pred_w1") or ""
    w2 = ctx:get_property("pred_w2") or ""
    w3 = ctx:get_property("pred_w3") or ""
  end)
  local list = compute(pctx, w1, w2, w3)
  for _, w in ipairs(list) do
    local ok, cand = pcall(Candidate, "prediction", seg.start, seg._end, w, "")
    if ok and cand then
      pcall(function() cand.quality = 50 end)
      yield(cand)
    end
  end
end

return M