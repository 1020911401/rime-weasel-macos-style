-- 等宽候选单元（收起单行 / 展开 4 排都用同一套窄格子）：
-- 给每个候选的 comment 补全角空格占位（comment 不上屏），
-- 使 Weasel 按 style/layout/max_width 换行时每行固定 5 个候选。
-- TARGET=8（4 个汉字宽）、candidate_spacing=8、max_width=520：展开 5 列总宽约 447px；仅展开时补宽，单行自然紧凑。
-- 影子候选（如 emoji 👋）的 comment 写不进去，就复制成普通 Candidate 再补。
--
-- 联想（prediction）候选在这里统一重排：
--   1) 个人历史（%APPDATA%\RimeImeHud\zh_history.txt，最近 4000 个上屏词）里的
--      「前两词 -> 下一词」「上一词 -> 下一词」优先；
--   2) 词库搭配表（lua/pred_extra.txt，由 tools/build_pred_extra.py 从雾凇词库生成）：
--      用最近上屏的 2~4 个字做前缀查表（考虑前面的输入，而不是只看最后一个词）；
--   3) predict.db 自带的候选兜底；
--   全部去重、过滤 emoji，最多 5 个。
local TARGET = 8
local PRED_LIMIT = 5
local t2s = nil
pcall(function() t2s = Opencc("t2s.json") end)

local function to_simplified_candidate(cand)
  local text = cand.text or ""
  local conv = text
  if t2s then
    pcall(function() conv = t2s:convert_text(text) or text end)
  end
  if conv == text then return cand end
  local ok, c2 = pcall(Candidate, "prediction", cand.start, cand._end, conv, cand.comment or "")
  if ok and c2 then return c2 end
  return cand
end

local function width_of(s)
  -- 按显示宽度计：CJK 2，ASCII 1；emoji 组合（VS16/ZWJ/肤色/键帽）整体按 2 计，避免宽度算大导致格子变窄错位
  local w, i, n = 0, 1, #s
  local skip_next = false
  while i <= n do
    local b = s:byte(i)
    local cp, len
    if b < 0x80 then
      cp = b; len = 1
    elseif b < 0xE0 then
      cp = b - 0xC0; len = 2
    elseif b < 0xF0 then
      cp = b - 0xE0; len = 3
    else
      cp = b - 0xF0; len = 4
    end
    if len > 1 then
      for k = 1, len - 1 do
        local nb = s:byte(i + k) or 0x80
        cp = cp * 64 + (nb - 0x80)
      end
    end
    if cp == 0xFE0E or cp == 0xFE0F or cp == 0x20E3 or cp == 0x200D then
      if cp == 0x200D then skip_next = true end
    elseif (cp >= 0x1F3FB and cp <= 0x1F3FF) or skip_next then
      skip_next = false
    else
      if cp < 0x80 then w = w + 1
      elseif cp < 0x1100 then w = w + 1
      else w = w + 2 end
    end
    i = i + len
  end
  return w
end

local function set_comment(cand, newcomment)
  local ok = pcall(function() cand.comment = newcomment end)
  local after = nil
  if ok then pcall(function() after = cand.comment end) end
  if after == newcomment then
    return cand
  end
  -- 影子候选 comment 写不进去：复制成普通 Candidate
  local ok2, c2 = pcall(Candidate, cand.type, cand.start, cand._end, cand.text or "", newcomment)
  if ok2 and c2 then return c2 end
  return cand
end

local function pad_cand(cand)
  local text = cand.text or ""
  local comment = cand.comment or ""
  local w = width_of(text) + width_of(comment)
  if w < TARGET then
    local pad = TARGET - w
    local extra = string.rep("　", pad // 2) .. ((pad % 2 == 1) and " " or "")
    return set_comment(cand, comment .. extra)
  elseif w == TARGET and comment == "" then
    return set_comment(cand, "\226\128\139")
  end
  return cand
end

local function is_prediction(cand)
  local ok, tp = pcall(function() return cand.type end)
  if ok and tp == "prediction" then return true end
  -- uniquifier 等包装后 type 可能不再是 prediction，检查 genuine
  local ok2, g = pcall(function() return cand:get_genuine() end)
  if ok2 and g then
    local ok3, gtp = pcall(function() return g.type end)
    if ok3 and gtp == "prediction" then return true end
  end
  return false
end

local function filter(input, env)
  local pad_on = false
  local allow_pred = false
  local ctx = nil
  pcall(function()
    ctx = env.engine.context
    pad_on = ctx:get_option("grid_expand") and true or false
    allow_pred = (ctx:get_property("pred_allow") == "1") and ctx:get_option("prediction_pref")
  end)
  local showed_pred = false
  for cand in input:iter() do
    if is_prediction(cand) then
      -- 联想候选只在刚上屏一个真实词的那次显示；切输入法/聚焦等产生的陈旧联想丢掉
      if allow_pred then
        if not showed_pred then
          showed_pred = true
          if ctx then pcall(function() ctx:set_property("pred_shown", "1") end) end
        end
        local pc = to_simplified_candidate(cand)
        -- 过滤 emoji 等非中文候选（emoji simplifier 会给联想词追加表情）
        local t = pc.text or ""
        if t:match("^[\228-\233][\128-\191][\128-\191]") then
          yield(pad_on and pad_cand(pc) or pc)
        end
      end
    else
      yield(pad_on and pad_cand(cand) or cand)
    end
  end
end

return filter
