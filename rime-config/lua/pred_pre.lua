-- 被 librime-predict 的 predictor 更早初始化（engine/processors 第 0 位），
-- 这样它的 update_notifier 回调会早于 Predictor 执行：
--  * 刚上屏真实中文词（pred_want=1）时，先打开 prediction 选项，让 Predictor 生成联想候选；
--  * 其余组合清空/失焦/选完联想词时，先把 prediction 关掉，Predictor 就不会留下零长度的联想占位
--    （否则 Weasel 会显示一个只有 ‸ 和状态图标的小空窗，并吞掉微信里的方向键/Shift+Enter）。
local function init(env)
  local ctx = env.engine.context
  local ok, hooked = pcall(function() return ctx:get_property("pred_pre_hook") end)
  if ok and hooked == "1" then return end
  pcall(function() ctx:set_property("pred_pre_hook", "1") end)
  pcall(function()
    ctx.update_notifier:connect(function(c)
      local want = ""
      pcall(function() want = c:get_property("pred_want") or "" end)
      local pref = true
      pcall(function() pref = c:get_option("prediction_pref") end)
      if want == "1" and pref then
        pcall(function() c:set_property("pred_want", "0") end)
        pcall(function()
          if not c:get_option("prediction") then c:set_option("prediction", true) end
        end)
      elseif c.input == "" and not c:is_composing() then
        pcall(function()
          c:set_property("pred_want", "0")
          if c:get_option("prediction") then c:set_option("prediction", false) end
        end)
      end
    end)
  end)
end

local function processor(key, env)
  return 2
end

return { init = init, func = processor }
