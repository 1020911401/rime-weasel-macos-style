-- 等宽候选单元（收起单行 / 展开 4 排都用同一套窄格子）：
-- 给每个候选的 comment 补全角空格占位（comment 不上屏），
-- 使 Weasel 按 style/layout/max_width 换行时每行固定 5 个候选。
-- TARGET=8（4 个汉字宽）、candidate_spacing=8、max_width=520：展开 5 列总宽约 447px；仅展开时补宽，单行自然紧凑。
-- 影子候选（如 emoji 👋）的 comment 写不进去，就复制成普通 Candidate 再补。
local TARGET = 8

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

local function filter(input, env)
  local pad_on = false
  pcall(function()
    pad_on = env.engine.context:get_option("grid_expand") and true or false
  end)
  if not pad_on then
    -- 单行收起：不补等宽，候选自然宽度、紧凑排布
    for cand in input:iter() do
      yield(cand)
    end
    return
  end
  for cand in input:iter() do
    local text = cand.text or ""
    local comment = cand.comment or ""
    local w = width_of(text) + width_of(comment)
    if w < TARGET then
      local pad = TARGET - w
      local extra = string.rep("　", pad // 2) .. ((pad % 2 == 1) and " " or "")
      yield(set_comment(cand, comment .. extra))
    elseif w == TARGET and comment == "" then
      -- 正好 4 个汉字宽的候选也放一个零宽字符当 comment，让它和补空格的候选一样有 comment 间距，4px 不差
      yield(set_comment(cand, "\226\128\139"))
    else
      yield(cand)
    end
  end
end

return filter
