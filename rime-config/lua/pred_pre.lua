-- 联想占位处理（lua_processor@*pred_pre，挂在 processors 最前）：
--  * 中文上屏后（grid_nav.commit_notifier 置 pred_want=1）：自己造一个零长度预测段
--    （tags 必须含 placeholder，否则 Compose 的 Trim 会把它删掉；tags 赋值要用 map 形式
--     { prediction = true, placeholder = true }，数组形式在 Weasel 0.18 的 librime-lua 报 invalid key to 'next'），
--    再调 env.engine:compose(ctx) 让引擎翻译这个段 → pred_zh.lua 出候选；
--  * Ctrl+Alt+P：联想总开关（开/关，不弹提示）；状态存 %APPDATA%\RimeImeHud\prediction_off.txt（文件存在=关闭），
--    与 F4 方案选单里的「关闭联想/开启联想」选项(option prediction_pref)双向同步，schema 切换 reset 后由 init 按文件拉回；
--  * 联想占位时按 Tab：采纳当前高亮的联想词并上屏（挂在 key_binder 之前，Tab 还没被转成 Shift+Right）；
--  * 联想占位时按 BackSpace / Esc：清掉联想并吃掉这次按键（不删除已上屏的内容）。
local function off_file()
  return (os.getenv("APPDATA") or "") .. "/RimeImeHud/prediction_off.txt"
end

local function is_off()
  local f = io.open(off_file(), "r")
  if f then f:close(); return true end
  return false
end

local function set_off(off)
  pcall(function()
    if off then
      local f = io.open(off_file(), "w")
      if f then f:write("1\n"); f:close() end
    else
      os.remove(off_file())
    end
  end)
end

local function is_pred_seg(seg)
  if not seg then return false end
  local ok, has = pcall(function() return seg:has_tag("prediction") end)
  if ok and has then return true end
  local st, en = -1, -1
  pcall(function() st = seg.start; en = seg._end end)
  if st == 0 and en == 0 then
    local ok2, c0 = pcall(function() return seg:get_candidate_at(0) end)
    if ok2 and c0 then
      local ok3, tp = pcall(function() return c0.type end)
      if ok3 and tp == "prediction" then return true end
    end
  end
  return false
end

local function init(env)
  local ctx = env.engine.context
  -- 持久状态以文件为准：schema 切换/重置会把 option reset 回默认值，这里按文件对齐
  pcall(function()
    local off = is_off()
    local opt = false
    pcall(function() opt = ctx:get_option("prediction_pref") end)
    if off and opt then pcall(function() ctx:set_option("prediction_pref", false) end) end
    ctx:set_property("pred_opt_last", off and "0" or "1")
  end)
  local ok, hooked = pcall(function() return ctx:get_property("pred_pre_hook") end)
  if ok and hooked == "1" then return end
  pcall(function() ctx:set_property("pred_pre_hook", "1") end)
  pcall(function()
    ctx.update_notifier:connect(function(c)
      -- 文件=关闭时强制拉回 option false（schema reset 后也能恢复）；option 被用户在 F4 里关掉时写文件持久化
      pcall(function()
        local opt = c:get_option("prediction_pref") and "1" or "0"
        if is_off() then
          if opt == "1" then
            c:set_property("pred_opt_last", "0")
            c:set_option("prediction_pref", false)
          end
        else
          local last = c:get_property("pred_opt_last")
          if last == "1" and opt == "0" then set_off(true) end
          if last ~= opt then c:set_property("pred_opt_last", opt) end
        end
      end)
      local want = ""
      pcall(function() want = c:get_property("pred_want") or "" end)
      if want ~= "1" then return end
      pcall(function() c:set_property("pred_want", "0") end)
      if c:is_composing() then return end
      if is_off() then return end
      local pref = false
      pcall(function() pref = c:get_option("prediction_pref") end)
      local ascii = false
      pcall(function() ascii = c:get_option("ascii_mode") end)
      if not pref or ascii then return end
      pcall(function()
        local comp = c.composition
        if not comp or not comp:empty() then return end
        c:set_property("pred_active", "1")
        c:set_property("pred_allow", "1")
        c:set_property("pred_shown", "0")
        local seg = Segment(0, 0)
        seg.tags = { prediction = true, placeholder = true }
        comp:push_back(seg)
        env.engine:compose(c)
      end)
    end)
  end)
end

local function processor(key, env)
  local ctx = env.engine.context
  local repr = key:repr()
  -- Ctrl+Alt+P：联想总开关（开/关不弹提示；关闭时立刻清掉正在显示的联想）
  if repr == "Control+Alt+p" or repr == "Control+Alt+P" then
    pcall(function()
      local cur = false
      pcall(function() cur = ctx:get_option("prediction_pref") end)
      local newv = not cur
      ctx:set_option("prediction_pref", newv)
      ctx:set_property("pred_opt_last", newv and "1" or "0")
      set_off(not newv)
      if not newv then
        local b = nil
        pcall(function() b = ctx.composition:back() end)
        if b and is_pred_seg(b) then
          ctx:clear()
          ctx:set_option("prediction", false)
        end
        ctx:set_property("pred_active", "0")
      end
    end)
    return 1
  end
  local back = nil
  pcall(function() back = ctx.composition:back() end)
  if back and is_pred_seg(back) then
    if repr == "BackSpace" or repr == "Escape" then
      pcall(function()
        ctx:clear()
        ctx:set_property("pred_active", "0")
      end)
      return 1
    elseif repr == "Tab" then
      -- Tab 采纳当前高亮的联想词（只上屏这一个词，不连环联想）
      pcall(function()
        local idx = back.selected_index or 0
        local cand = back:get_candidate_at(idx)
        if not cand then return end
        local exp = cand.text
        ctx:highlight(idx)
        ctx:select(idx)
        if ctx:is_composing() then
          local c2 = ctx:get_selected_candidate()
          if c2 and c2.text == exp then ctx:commit() end
        end
        ctx:set_option("prediction", false)
        ctx:set_property("pred_active", "0")
      end)
      return 1
    else
      -- 其它按键（标点 - . , ; 字母 6-0、Ctrl+C 等）：先取消联想占位，再放行让按键按正常流程处理。
      -- 不这样做的话联想占位期间按 '-' 会被 key_binder 当成 Page_Up（has_menu=true）吞掉，联想窗不动也不上屏，
      -- 微信里连续输入 '-----' 就表现为卡住；字母也要清掉占位才能重新组字。
      local pass = (repr == "space" or repr == "Left" or repr == "Right" or repr == "Home"
        or repr == "End" or repr == "Return" or repr == "KP_Enter" or repr == "Shift+Return"
        or repr == "Shift+space" or repr == "Control+Return"
        or repr == "1" or repr == "2" or repr == "3" or repr == "4" or repr == "5"
        or repr == "KP_1" or repr == "KP_2" or repr == "KP_3" or repr == "KP_4" or repr == "KP_5")
      local modifier_only = (repr == "Shift_L" or repr == "Shift_R" or repr == "Control_L"
        or repr == "Control_R" or repr == "Alt_L" or repr == "Alt_R" or repr == "Caps_Lock"
        or repr == "Meta_L" or repr == "Meta_R" or repr == "Super_L" or repr == "Super_R")
      if not pass and not modifier_only then
        pcall(function()
          ctx:set_option("prediction", false)
          ctx:clear()
          ctx:set_property("pred_active", "0")
        end)
        return 2
      end
    end
  end
  return 2
end

return { init = init, func = processor }
