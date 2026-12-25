-- 联想占位处理（lua_processor@*pred_pre，挂在 processors 最前）：
--  * 中文上屏后（grid_nav.commit_notifier 置 pred_want=1）：自己造一个零长度预测段
--    （tags 必须含 placeholder，否则 Compose 的 Trim 会把它删掉；tags 赋值要用 map 形式
--     { prediction = true, placeholder = true }，数组形式在 Weasel 0.18 的 librime-lua 报 invalid key to 'next'），
--    再调 env.engine:compose(ctx) 让引擎翻译这个段 → pred_zh.lua 出候选；
--  * 联想占位时按 Tab：采纳当前高亮的联想词并上屏（挂在 key_binder 之前，Tab 还没被转成 Shift+Right）；
--  * 联想占位时按 BackSpace / Esc：清掉联想并吃掉这次按键（不删除已上屏的内容）。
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
  local ok, hooked = pcall(function() return ctx:get_property("pred_pre_hook") end)
  if ok and hooked == "1" then return end
  pcall(function() ctx:set_property("pred_pre_hook", "1") end)
  pcall(function()
    ctx.update_notifier:connect(function(c)
      local want = ""
      pcall(function() want = c:get_property("pred_want") or "" end)
      if want ~= "1" then return end
      pcall(function() c:set_property("pred_want", "0") end)
      if c:is_composing() then return end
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
    end
  end
  return 2
end

return { init = init, func = processor }
