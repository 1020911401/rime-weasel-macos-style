-- 候选窗导航（仿 macOS 手感，4 排展开版）：
--   默认（菜单 page_size=5）：单行 5 个，自然宽度、紧凑间距；
--   ↑/↓：切到 page_size=20 的展开方案（rime_ice_expand，4 排 × 5 列，共 20 个），
--         当前输入自动恢复、高亮落在 20 页内原来的排再上/下一排；
--   展开后：↑/↓ 跳上/下一排同列（第一排再按 ↑ 收起回单行 5 个），
--           ←/→ 逐词，数字 1-5 选当前排第 d 个并上屏；空格上屏后自动收起；
--   任何上屏（空格/数字/回车/标点）后由 commit_notifier 自动切回收起态；
--   Page_Up/Page_Down、- / = 与右侧 < > 翻页箭头仍走 librime 默认翻页。
local COLS = 5
local PS_SMALL = 5
local PS_BIG = 20
local SMALL_ID = "rime_ice"
local BIG_ID = "rime_ice_expand"

-- 「完整内容」停止联想：
--   * 一次上屏 >= STOP_LEN 个字（整词/整句）→ 本轮不再弹联想（上下文仍保留，下一词照常联想）
--   * 上屏以句末语气词结尾（标点/英文/数字走非中文分支，本来就清空上下文）→ 句子结束：清空上下文且不联想
local STOP_LEN = 6
local SENT_END = {
  ["吗"] = true, ["呢"] = true, ["吧"] = true, ["啊"] = true, ["呀"] = true,
  ["哦"] = true, ["嘛"] = true, ["啦"] = true, ["喽"] = true, ["咯"] = true,
  ["哇"] = true, ["噢"] = true, ["哈"] = true,
}
local function utf8_chars_of(s)
  local out = {}
  for ch in s:gmatch("[%z\1-\127\194-\244][\128-\191]*") do out[#out + 1] = ch end
  return out
end

-- 展开方案：复制编译好的 rime_ice.schema.yaml，只改 page_size 与 schema_id。
-- Schema::page_size 是加载时缓存的（config:set_int 运行时不生效），只能切 Schema。
local function ensure_variant()
  pcall(function()
    local dir = (os.getenv("APPDATA") or "") .. "/Rime/build/"
    local f = io.open(dir .. "rime_ice.schema.yaml", "rb")
    if not f then return end
    local data = f:read("*a")
    f:close()
    data = data:gsub("page_size: 5", "page_size: 20", 1)
    data = data:gsub("schema_id: rime_ice", "schema_id: rime_ice_expand", 1)
    local o = io.open(dir .. "rime_ice_expand.schema.yaml", "wb")
    if o then
      o:write(data)
      o:close()
    end
  end)
end

local function init(env)
  pcall(function()
    local ctx = env.engine.context
    -- 每个 server 生命周期只生成一次展开方案；ApplySchema 重建组件时属性仍在
    local ready = ""
    pcall(function() ready = ctx:get_property("grid_variant_ready") or "" end)
    if ready ~= "1" then
      ensure_variant()
      ctx:set_property("grid_variant_ready", "1")
    end
    -- 只挂一次 commit_notifier（属性名不以 _ 开头，不会被 ClearTransientOptions 清掉）
    local hooked = ""
    pcall(function() hooked = ctx:get_property("grid_nav_hook") or "" end)
    if hooked == "1" then return end
    ctx:set_property("grid_nav_hook", "1")
    ctx.commit_notifier:connect(function(c)
      -- 联想令牌：只有「真实选词上屏」（不是选联想词）才允许下一轮联想显示；
      -- 显示过后 pred_shown=1，后续组合被清空（切输入法/失焦/Esc）时 update 钩子会把 pred_allow 关掉
      pcall(function()
        local cand = c:get_selected_candidate()
        local is_pred = false
        if cand then
          local ok, tp = pcall(function() return cand.type end)
          if ok and tp == "prediction" then is_pred = true end
          if not is_pred then
            local ok2, g = pcall(function() return cand:get_genuine() end)
            if ok2 and g then
              local ok3, gtp = pcall(function() return g.type end)
              if ok3 and gtp == "prediction" then is_pred = true end
            end
          end
        end
        c:set_property("pred_allow", is_pred and "0" or "1")
        c:set_property("pred_shown", "0")
        -- 联想上下文：记录最近上屏的中文（pred_ctx 整句最多 48 字，pred_w1~w3 最近三个词），
        -- 并把上屏的中文词追加到 zh_history.txt 供个人联想统计（grid_pad.lua 读取）
        local txt = nil
        if cand then pcall(function() txt = cand.text end) end
        local has_cjk = txt and txt ~= "" and txt:match("[\228-\233][\128-\191][\128-\191]") ~= nil
        local complete, sentence_end = false, false
        if has_cjk then
          local tchars = utf8_chars_of(txt)
          sentence_end = SENT_END[tchars[#tchars] or ""] == true
          complete = sentence_end or #tchars >= STOP_LEN
          if sentence_end then
            c:set_property("pred_ctx", "")
            c:set_property("pred_w1", "")
            c:set_property("pred_w2", "")
            c:set_property("pred_w3", "")
          else
            local ctx = ""
            pcall(function() ctx = c:get_property("pred_ctx") or "" end)
            ctx = ctx .. txt
            local chars = {}
            for ch in ctx:gmatch("[%z\1-\127\194-\244][\128-\191]*") do chars[#chars + 1] = ch end
            while #chars > 48 do table.remove(chars, 1) end
            c:set_property("pred_ctx", table.concat(chars))
            local w1, w2 = "", ""
            pcall(function() w1 = c:get_property("pred_w1") or "" end)
            pcall(function() w2 = c:get_property("pred_w2") or "" end)
            c:set_property("pred_w3", w2)
            c:set_property("pred_w2", w1)
            c:set_property("pred_w1", txt)
          end
          pcall(function()
            local dir = (os.getenv("APPDATA") or "") .. "/RimeImeHud/"
            local f = io.open(dir .. "zh_history.txt", "a")
            if f then f:write(txt, "\n"); f:close() end
          end)
        else
          c:set_property("pred_ctx", "")
          c:set_property("pred_w1", "")
          c:set_property("pred_w2", "")
          c:set_property("pred_w3", "")
        end
        local want = "0"
        if (not is_pred) and has_cjk and not complete then
          local ascii = false
          pcall(function() ascii = c:get_option("ascii_mode") end)
          if not ascii then want = "1" end
        end
        c:set_property("pred_want", want)
        if want ~= "1" then c:set_property("pred_active", "0") end
      end)
      local ps = env.engine.schema and env.engine.schema.page_size or 0
      if ps >= PS_BIG then
        pcall(function() env.engine:apply_schema(Schema(SMALL_ID)) end)
        pcall(function() c:set_option("grid_expand", false) end)
      end
    end)
    local hooked2 = ""
    pcall(function() hooked2 = ctx:get_property("pred_update_hook") or "" end)
    if hooked2 ~= "1" then
      ctx:set_property("pred_update_hook", "1")
      ctx.update_notifier:connect(function(c)
        local ok, shown = pcall(function() return c:get_property("pred_shown") end)
        if ok and shown == "1" and c.input == "" then
          pcall(function()
            c:set_property("pred_allow", "0")
            c:set_property("pred_shown", "0")
          end)
        end
      end)
    end
  end)
end

local function processor(key, env)
  if key:release() then return 2 end
  local ctx = env.engine.context
  if not ctx:is_composing() then return 2 end
  local seg = ctx.composition:back()
  if not seg then return 2 end
  local repr = key:repr()
  -- 联想候选态：光标/换行/发送类按键不拦截，关掉联想占位后交还给应用
  local predMode = false
  pcall(function() predMode = seg:has_tag("prediction") end)
  if not predMode then
    -- 联想占位段没有 tag（Weasel 0.18 的 lua 不能写 seg.tags），看候选类型识别
    pcall(function()
      local c0 = seg:get_candidate_at(0)
      if c0 then
        local ok, tp = pcall(function() return c0.type end)
        if ok and tp == "prediction" then predMode = true end
      end
    end)
  end
  if predMode then
    if repr == "space" then
      -- 联想态空格：只取消联想，不选词也不输出空格（避免误上屏不想要的联想词）
      pcall(function()
        ctx:set_option("prediction", false)
        ctx:clear()
        ctx:set_property("pred_active", "0")
      end)
      return 1
    end
    if repr == "Left" or repr == "Right" or repr == "Home" or repr == "End"
       or repr == "Return" or repr == "KP_Enter" or repr == "Shift+Return"
       or repr == "Shift+space" or repr == "Control+Return" then
      pcall(function()
        ctx:set_option("prediction", false)
        ctx:clear()
        ctx:set_property("pred_active", "0")
      end)
      return 2
    end
  end
  if not ctx:has_menu() then return 2 end
  local menu = seg.menu
  if not menu then return 2 end

  local ps = env.engine.schema.page_size or PS_SMALL
  local expanded = ps >= PS_BIG
  if not expanded then ps = PS_SMALL end

  local idx = seg.selected_index or 0
  local page = math.floor(idx / ps)
  local li = idx % ps
  local row = math.floor(li / COLS)
  local col = li % COLS
  local rows = math.max(1, math.floor(ps / COLS))

  local function count(n)
    if n < 0 then return 0 end
    return menu:prepare(n + 1) or 0
  end
  local function exists(n)
    return n >= 0 and count(n) > n
  end
  local function go(n)
    ctx:highlight(n)
    return 1
  end
  local function selected_text()
    local r = nil
    pcall(function()
      local c = ctx:get_selected_candidate()
      if c then r = c.text end
    end)
    return r
  end
  local function commit_idx(t)
    ctx:highlight(t)
    local exp = selected_text()
    ctx:select(t)
    -- 联想模式：select 上屏后可能立刻留下下一轮联想候选（仍在 composing），此时不能再 commit，
    -- 否则会把联想出的下一个词也一并上屏（如 你好嗎 + 的）。只有原候选仍未上屏时才补 commit。
    if ctx:is_composing() then
      local now = selected_text()
      if exp ~= nil and now == exp then ctx:commit() end
    end
  end
  local function switch_to(id, saved, target, expand)
    local want = (id == BIG_ID) and PS_BIG or PS_SMALL
    local cur = env.engine.schema and env.engine.schema.page_size or 0
    if cur == want then
      pcall(function() ctx:set_option("grid_expand", expand and true or false) end)
      if target then pcall(function() ctx:highlight(target) end) end
      return true
    end
    local ok = false
    pcall(function()
      local sch = Schema(id)
      env.engine:apply_schema(sch)
      ok = true
    end)
    if ok and saved and #saved > 0 then
      pcall(function()
        ctx:push_input(saved)
        ctx:refresh_non_confirmed_composition()
      end)
    end
    pcall(function() ctx:set_option("grid_expand", expand and true or false) end)
    if ok and target then pcall(function() ctx:highlight(target) end) end
    return ok
  end

  if not expanded then
    -- ---------- 收起：单行 5 个 ----------
    if repr == "Down" or repr == "Up" then
      local base = math.floor(idx / PS_BIG) * PS_BIG
      -- 20 个页里至少要有第二排才展开
      if not exists(base + COLS) then return 1 end
      local r = math.floor((idx - base) / COLS)
      local nr = r
      if repr == "Down" and r + 1 < (PS_BIG / COLS) then nr = r + 1 end
      if repr == "Up" and r > 0 then nr = r - 1 end
      local target = base + nr * COLS + col
      if not exists(target) then target = idx end
      switch_to(BIG_ID, ctx.input, target, true)
      return 1
    elseif repr == "Left" then
      if idx > 0 then return go(idx - 1) end
      return 1
    elseif repr == "Right" then
      if exists(idx + 1) then return go(idx + 1) end
      return 1
    elseif #repr == 1 and repr >= "1" and repr <= "5" then
      local d = string.byte(repr) - string.byte("0")
      local target = page * PS_SMALL + (d - 1)
      if exists(target) then commit_idx(target) end
      return 1
    end
    return 2
  end

  -- ---------- 展开：4 排 × 5 列 ----------
  if repr == "Up" then
    if row > 0 then
      local target = idx - COLS
      if exists(target) then return go(target) end
      return 1
    end
    -- 第一排再按 ↑：收起回单行 5 个
    switch_to(SMALL_ID, ctx.input, idx, false)
    return 1
  elseif repr == "Down" then
    local target = idx + COLS
    if row + 1 < rows and exists(target) then return go(target) end
    local np = (page + 1) * ps
    if exists(np) then return go(np) end
    return 1
  elseif repr == "Left" then
    if idx > 0 then return go(idx - 1) end
    return 1
  elseif repr == "Right" then
    if exists(idx + 1) then return go(idx + 1) end
    return 1
  elseif repr == "Escape" or (repr == "BackSpace" and #ctx.input <= 1) then
    -- 取消 / 删光输入：清空组合并收起回单行
    pcall(function() ctx:clear() end)
    switch_to(SMALL_ID, "", nil, false)
    return 1
  elseif repr == "space" then
    local exp = selected_text()
    ctx:confirm_current_selection()
    if ctx:is_composing() then
      local now = selected_text()
      if exp ~= nil and now == exp then ctx:commit() end
    end
    if not ctx:is_composing() then switch_to(SMALL_ID, "", nil, false) end
    return 1
  elseif #repr == 1 and repr >= "1" and repr <= "5" then
    local d = string.byte(repr) - string.byte("0")
    local target = page * ps + row * COLS + (d - 1)
    if exists(target) then
      commit_idx(target)
      if not ctx:is_composing() then switch_to(SMALL_ID, "", nil, false) end
    end
    return 1
  end
  return 2
end

return { init = init, func = processor }