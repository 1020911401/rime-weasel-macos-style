-- 等宽候选单元（收起单行 / 展开 4 排都用同一套窄格子）：
-- 给每个候选的 comment 补全角空格占位（comment 不上屏），
-- 使 Weasel 按 style/layout/max_width 换行时每行固定 5 个候选。
-- TARGET=8（4 个汉字宽）配合 max_width=540：5 列总宽约 455px，比之前的 6 字宽（~615px）窄。
-- 影子候选（如 emoji 👋）的 comment 写不进去，就复制成普通 Candidate 再补。
local TARGET = 8

local function width_of(s)
  local w, i, n = 0, 1, #s
  while i <= n do
    local b = s:byte(i)
    if b < 0x80 then
      w = w + 1; i = i + 1
    elseif b >= 0xF0 then
      w = w + 2; i = i + 4   -- 4-byte (emoji 等)
    elseif b >= 0xE0 then
      w = w + 2; i = i + 3   -- 3-byte CJK
    elseif b >= 0xC0 then
      w = w + 1; i = i + 2
    else
      i = i + 1
    end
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
