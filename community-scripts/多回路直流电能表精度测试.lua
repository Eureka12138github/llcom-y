--[[
功能：多回路直流电能表精度测试（并发采样分层架构）
环境：LLCOM-Y V2.0.06、Lua 5.3

================================================================================
【重要提示】
1. 本脚本支持有符号（I32/I64）和无符号（U32/U64）的完整解析：
   - 如果您确认电表只会输出正数，请设 IS_SIGNED = false。
   - 如果电能存在负值（如反向电能），请设 IS_SIGNED = true。
2. 通过修改 REG_COUNT_PER_CHANNEL 适配不同的寄存器数量：
   - U32：REG_COUNT_PER_CHANNEL = 2，倍率一般 0.01
   - I64：REG_COUNT_PER_CHANNEL = 4，倍率一般 0.0001
3. 测试结束/中止时会通过 apiNotify 弹出托盘提示（✅ 通过 / ❌ 未通过或中止）。
   提示正文里写的是「事件发生时间」（判定完成/发生异常的那一刻），
   不是气泡弹出的时刻——气泡可能因界面日志排队晚几毫秒，看时间以正文为准。
================================================================================
]]

-- ============================================================
--  【用户配置区】
-- ============================================================

-- 1. 测试输入（必须提供电能或时间之一）
local VOLTAGE_V = 100.0
local CURRENT_A = 100.0
local TARGET_ENERGY_KWH = 1.50     -- 若填 nil，则由 TARGET_TIME_S 反算
local TARGET_TIME_S = nil          -- 若 TARGET_ENERGY_KWH 已提供，此项填 nil

-- 2. 判定容差
local TOLERANCE_PERCENT = 2.0      -- 0.5级表填 0.5，1级表填 1.0

-- 3. 待测通道配置（地址必须连续）
local TEST_CHANNELS = {
    { name = "第1路", reg_addr = 0x800A },
 --  { name = "第2路", reg_addr = 0x800C },
}

-- 4. 【核心适配参数】每路占用几个寄存器？是否有符号？
local REG_COUNT_PER_CHANNEL = 2    -- U32填2，I64填4
local IS_SIGNED = false            -- 【新增】是否为有符号数（true=I32/I64, false=U32/U64）
local ENERGY_RATIO = 0.01        -- 电表倍率（0.0001 kWh/LSB，请按铭牌确认）

-- 5. Modbus 通信参数
local MODBUS_SLAVE_ID = 0x01
local ENERGY_START_REG = TEST_CHANNELS[1].reg_addr
local CHANNEL_COUNT = #TEST_CHANNELS

-- 自动推算总寄存器数量
local START_REG = TEST_CHANNELS[1].reg_addr
local END_REG = TEST_CHANNELS[CHANNEL_COUNT].reg_addr
local ENERGY_REG_COUNT = (END_REG - START_REG) + REG_COUNT_PER_CHANNEL

-- 6. 轮询与超时
local POLL_INTERVAL_MS = 200
local RECV_TIMEOUT_MS = 500
local START_COUNTDOWN_S = 10

-- 7. 日志开关
local ENABLE_DEBUG_LOG = false
local ENABLE_FILE_LOG = true
local LOG_BASENAME = "energy_accuracy_test"
local LOG_FILE = apiGetPath() .. "/logs/" .. LOG_BASENAME .. "_" .. os.date("%Y%m%d_%H%M") .. ".log"

-- 8. 完成通知标题（apiNotify 使用）
local NOTIFY_TITLE = "电能精度测试"

-- ============================================================
--  【全局状态与前置声明】
-- ============================================================

local latest = {}
local is_running = true
local sampler_paused = false
local writeFileLog

-- ------------------------------------------------------------
--  【事件时间工具】
--  约定：日志/通知里写的都是「事件发生时间」，而不是消息被显示的时刻。
--  apiNotify 的气泡在 LLCOM 里会排在日志渲染之后弹出（保证先看到结果再收到提醒），
--  因此气泡的物理弹出时间可能略晚；把事件时间写进正文，任何时候都能对照。
-- ------------------------------------------------------------

-- apiNowMs() 返回 Unix 毫秒时间戳，换成本地墙钟时间字符串（精确到毫秒，与日志行首时间戳一致）
local function eventClock(apiMs)
    local whole = math.floor(apiMs / 1000)
    local ms = math.floor(apiMs) % 1000
    return os.date("%Y-%m-%d %H:%M:%S", whole) .. string.format(".%03d", ms)
end

local function nowClock()
    return eventClock(apiNowMs())
end

local function onUartData(data)
    if data and #data > 0 then
        sys.publish("UART_DATA", data)
    end
end
apiSetCb("uart", onUartData)

local function abort(msg)
    log.error("ACCURACY", msg)
    writeFileLog("中止: " .. msg)
    is_running = false
    -- 中止通知（红色语义用 ❌ 前缀体现）；时间放在前面，长文本被截断也不影响看到时刻
    apiNotify(NOTIFY_TITLE, "❌ 测试中止（" .. nowClock() .. "）：" .. msg)
end

-- ============================================================
--  【工具函数区】
-- ============================================================

local function crc16_modbus(data)
    local crc = 0xFFFF
    for i = 1, #data do
        crc = crc ~ string.byte(data, i)
        for _ = 1, 8 do
            local lsb = crc & 0x0001
            crc = crc >> 1
            if lsb == 1 then crc = crc ~ 0xA001 end
        end
    end
    return string.char(crc & 0xFF, (crc >> 8) & 0xFF)
end

function writeFileLog(msg)
    if not ENABLE_FILE_LOG then return end
    local f = io.open(LOG_FILE, "a")
    if f then
        f:write(os.date("%Y-%m-%d %H:%M:%S") .. " | " .. msg .. "\n")
        f:close()
    end
end

-- 解析数值（支持 U32/I32/U64/I64）
local function parseValue(data, offset)
    if REG_COUNT_PER_CHANNEL == 2 then
        -- 32 位解析
        local b1 = string.byte(data, offset)
        local b2 = string.byte(data, offset + 1)
        local b3 = string.byte(data, offset + 2)
        local b4 = string.byte(data, offset + 3)
        local val = (b1 << 24) | (b2 << 16) | (b3 << 8) | b4

        if IS_SIGNED then
            -- 判断符号位（最高位为 1 表示负数）
            if (val & 0x80000000) ~= 0 then
                val = val - 0x100000000 -- 转为有符号数
            end
        end
        return val
    else
        -- 64 位解析
        local b1 = string.byte(data, offset)
        local b2 = string.byte(data, offset + 1)
        local b3 = string.byte(data, offset + 2)
        local b4 = string.byte(data, offset + 3)
        local b5 = string.byte(data, offset + 4)
        local b6 = string.byte(data, offset + 5)
        local b7 = string.byte(data, offset + 6)
        local b8 = string.byte(data, offset + 7)

        -- 因为 Lua 5.3 的整数是 64 位，我们可以用无符号拼接
        local val = b8
        val = val + (b7 << 8)
        val = val + (b6 << 16)
        val = val + (b5 << 24)
        val = val + (b4 << 32)
        val = val + (b3 << 40)
        val = val + (b2 << 48)
        val = val + (b1 << 56)

        if IS_SIGNED then
            -- 判断符号位（最高位为 1 表示负数）
            if (b1 & 0x80) ~= 0 then
                -- 取反加一（补码转原码），或用 Lua 原生方式转 signed int64
                -- 注意：Lua 5.3 对 64位整型处理，最高位为1时会自动变成负数
                -- 但上面加法可能导致超范围，这里做个安全转换
                val = -(~val + 1)
            end
        end
        return val
    end
end

local function padStr(s, width)
    local len, i = 0, 1
    while i <= #s do
        local b = string.byte(s, i)
        if b >= 0xF0 then len = len + 2; i = i + 4
        elseif b >= 0xE0 then len = len + 2; i = i + 3
        elseif b >= 0xC0 then len = len + 1; i = i + 2
        else len = len + 1; i = i + 1 end
    end
    return s .. string.rep(" ", math.max(0, width - len))
end

local function tryExtractFrame(buf)
    if #buf < 5 then return nil, 0 end

    local addr = string.byte(buf, 1)
    local func = string.byte(buf, 2)

    if func >= 0x80 then
        if #buf < 5 then return nil, 0 end
        local frame = buf:sub(1, 5)
        local crcRecv = frame:sub(4, 5)
        local crcCalc = crc16_modbus(frame:sub(1, 3))
        if crcRecv ~= crcCalc then return nil, 1 end
        log.warn("ACCURACY", string.format("Modbus 异常响应: 功能码=0x%02X, 异常码=0x%02X", func, string.byte(buf, 3)))
        return -1, 5
    end

    if func ~= 0x03 then return nil, 1 end

    local byteCount = string.byte(buf, 3)
    local frameLen = 5 + byteCount
    if #buf < frameLen then return nil, 0 end

    local frame = buf:sub(1, frameLen)
    local crcRecv = frame:sub(frameLen - 1, frameLen)
    local crcCalc = crc16_modbus(frame:sub(1, frameLen - 2))
    if crcRecv ~= crcCalc then
        log.warn("ACCURACY", "响应帧 CRC 校验失败，丢弃首字节")
        return nil, 1
    end

    if addr ~= MODBUS_SLAVE_ID then
        log.warn("ACCURACY", string.format("从站地址不匹配: 收到0x%02X, 期望0x%02X", addr, MODBUS_SLAVE_ID))
        return nil, frameLen
    end

    -- 检查字节数是否匹配
    local expectedBytes = CHANNEL_COUNT * REG_COUNT_PER_CHANNEL * 2
    if byteCount ~= expectedBytes then
        log.warn("ACCURACY", string.format("字节数异常(期望%d): %d", expectedBytes, byteCount))
        return nil, frameLen
    end

    return frame:sub(4, 3 + byteCount), frameLen
end

-- ============================================================
--  【采样协程】
-- ============================================================

sys.taskInit(function()
    sys.wait(1000)
    local nextPollMs = apiNowMs()
    local first_fail_logged = false

    while is_running do
        if sampler_paused then
            sys.publish("SAMPLER_PAUSED")
            sys.wait(100)
            nextPollMs = apiNowMs()
        else
            local waitMs = nextPollMs - apiNowMs()
            if waitMs > 0 then sys.wait(waitMs) end

            while sys.waitUntil("UART_DATA", 10) do end
            sys.wait(20)

            local cycleStartMs = apiNowMs()

            local ok, err = pcall(function()
                local frame = string.char(
                    MODBUS_SLAVE_ID, 0x03,
                    (ENERGY_START_REG >> 8) & 0xFF, ENERGY_START_REG & 0xFF,
                    (ENERGY_REG_COUNT >> 8) & 0xFF, ENERGY_REG_COUNT & 0xFF
                )
                frame = frame .. crc16_modbus(frame)

                local sendOk, sendResult = pcall(function() return apiSend("uart", frame) end)
                if sendOk and sendResult == true then
                    local buf = ""
                    local deadlineMs = apiNowMs() + RECV_TIMEOUT_MS
                    local success = false

                    while apiNowMs() < deadlineMs do
                        local remainMs = deadlineMs - apiNowMs()
                        if remainMs <= 0 then break end
                        local got, data = sys.waitUntil("UART_DATA", remainMs)
                        if not got then break end
                        buf = buf .. data
                        local payload, consumed = tryExtractFrame(buf)

                        if type(payload) == "string" then
                            local nowMs = apiNowMs()
                            local bytesPerChannel = REG_COUNT_PER_CHANNEL * 2
                            for i = 1, CHANNEL_COUNT do
                                local offset = 1 + (i - 1) * bytesPerChannel
                                if #payload >= (i * bytesPerChannel) then
                                    local reg = TEST_CHANNELS[i].reg_addr
                                    latest[reg] = { raw = parseValue(payload, offset), ms = nowMs }
                                end
                            end
                            success = true
                            break
                        elseif consumed > 0 then
                            buf = buf:sub(consumed + 1)
                        end
                    end
                    if not success then
                        if ENABLE_DEBUG_LOG or not first_fail_logged then
                            log.warn("ACCURACY", "采样失败（可能设备未上电或串口未打开）")
                            first_fail_logged = true
                        end
                    else
                        first_fail_logged = false
                    end
                end
            end)
            if not ok then
                log.warn("ACCURACY", "采样循环异常: " .. tostring(err))
            end

            local nowMs = apiNowMs()
            local targetNextMs = cycleStartMs + POLL_INTERVAL_MS
            if targetNextMs > nowMs then
                nextPollMs = targetNextMs
            else
                nextPollMs = nowMs + 50
            end

            sys.publish("POLL_TICK")
        end
    end
    apiUnsetCb("uart", onUartData)
end)

-- ============================================================
--  【判定协程】
-- ============================================================

local function waitForRaw(regAddr, oldRaw, timeoutMs)
    local startMs = apiNowMs()
    while apiNowMs() - startMs < timeoutMs do
        local d = latest[regAddr]
        if d and (oldRaw == nil or d.raw ~= oldRaw) then return d.raw end
        sys.waitUntil("POLL_TICK", 200)
    end
    return nil
end

local function testSingleChannel(ch, targetEnergyReal, targetTime, deltaRaw, maxJumpWaitS, idx)
    local name = ch.name
    local reg = ch.reg_addr
    local result = { name = name, idx = idx, status = "失败", base = nil, final = nil, actualSec = 0, errorPercent = 0, msg = nil }

    log.info("ACCURACY", string.format(">>> 开始测试 [%s] <<<", name))
    writeFileLog(string.format("[%s] 开始测试", name))

    -- 阶段 0
    local initData = latest[reg]
    if not initData then
        sys.waitUntil("POLL_TICK", 5000)
        initData = latest[reg]
    end
    if not initData then
        log.error("ACCURACY", string.format("[%s] 无法获取初始电能，跳过。", name))
        result.msg = "无初始数据"
        writeFileLog(string.format("[%s] 无初始数据", name))
        return result
    end
    local initRaw = initData.raw
    log.info("ACCURACY", string.format("[%s] 初始值: %.4f kWh", name, initRaw * ENERGY_RATIO))

    -- 阶段 1
    local baseRaw, startMs = nil, nil
    local waitStartMs = apiNowMs()
    local lastLogSec = 0

    log.info("ACCURACY", string.format("[%s] 已进入等待跳变状态，正在监测数据变化...", name))

    while baseRaw == nil do
        local elapsed = (apiNowMs() - waitStartMs) // 1000
        if elapsed > maxJumpWaitS then
            log.error("ACCURACY", string.format("[%s] 等待跳变超时 (%ds)，跳过。", name, maxJumpWaitS))
            result.msg = "等待跳变超时"
            writeFileLog(string.format("[%s] 等待跳变超时", name))
            return result
        end

        local nextLogInterval = (lastLogSec == 0) and 10 or 30
        if elapsed - lastLogSec >= nextLogInterval then
            local curData = latest[reg]
            local curVal = curData and (curData.raw * ENERGY_RATIO) or initRaw * ENERGY_RATIO
            log.info("ACCURACY", string.format("[%s] 等待跳变中... 已等待 %d 秒 (当前值: %.4f kWh)",
                        name, elapsed, curVal))
            lastLogSec = elapsed
        end

        local v = waitForRaw(reg, initRaw, 1000)
        if v then
            if v < initRaw then
                log.error("ACCURACY", string.format("[%s] 电能值发生回退 (%.4f -> %.4f)，检测中止。", name, initRaw * ENERGY_RATIO, v * ENERGY_RATIO))
                result.status = "异常"
                result.msg = "电能回退"
                writeFileLog(string.format("[%s] 电能值回退中止", name))
                return result
            end
            baseRaw = v
            startMs = apiNowMs()
            log.info("ACCURACY", string.format("[%s] 跳变！基值 %.4f kWh", name, baseRaw * ENERGY_RATIO))
            writeFileLog(string.format("[%s] 跳变！基值 %.4f kWh", name, baseRaw * ENERGY_RATIO))
        end
    end

    result.base = baseRaw

    -- 阶段 2
    local endMs, finalRaw = nil, baseRaw
    local monitorStartMs = apiNowMs()
    local lastMonLogSec = 0

    while true do
        local v = waitForRaw(reg, finalRaw, 1000)
        if v then
            if v < baseRaw then
                log.error("ACCURACY", string.format("[%s] 监测中电能发生回退，强制终止。", name))
                result.status = "异常"
                result.msg = "电能回退"
                writeFileLog(string.format("[%s] 监测中电能回退中止", name))
                return result
            end
            finalRaw = v
            if (v - baseRaw) >= deltaRaw then
                endMs = apiNowMs()
                log.info("ACCURACY", string.format("[%s] 增量完成！终值 %.4f kWh，耗时 %.2f s",
                    name, finalRaw * ENERGY_RATIO, (endMs - startMs) / 1000.0))
                break
            end
        end

        local monElapsed = (apiNowMs() - monitorStartMs) // 1000

        if monElapsed - lastMonLogSec >= 10 then
            local curData = latest[reg]
            local currentRaw = curData and curData.raw or finalRaw
            local currentDelta = (currentRaw - baseRaw) * ENERGY_RATIO
            local progress = math.min(100, math.floor((currentRaw - baseRaw) / deltaRaw * 100))
            log.info("ACCURACY", string.format("[%s] 监测中... 已运行 %d s，当前增量 %.4f kWh (进度 %d%%)",
                        name, monElapsed, currentDelta, progress))
            lastMonLogSec = monElapsed
        end

        if monElapsed > targetTime * 3 then
            result.status = "超时"
            result.msg = "监测超时"
            log.error("ACCURACY", string.format("[%s] 监测超时，强制终止。", name))
            writeFileLog(string.format("[%s] 监测超时", name))
            return result
        end
    end

    -- 阶段 3
    local actualSec = (endMs - startMs) / 1000.0
    if actualSec <= 0 then
        result.status = "时钟异常"
        result.msg = "时间倒流"
        writeFileLog(string.format("[%s] 时钟异常（时间倒流）", name))
        return result
    elseif actualSec > targetTime * 2 then
        result.status = "时钟异常"
        result.msg = "时间前跳"
        writeFileLog(string.format("[%s] 时钟异常（时间前跳）", name))
        return result
    end

    local errorPercent = (actualSec - targetTime) / targetTime * 100.0
    local pass = math.abs(errorPercent) <= TOLERANCE_PERCENT

    result.final = finalRaw
    result.actualSec = actualSec
    result.errorPercent = errorPercent
    result.status = pass and "合格" or "不合格"

    writeFileLog(string.format("[%s] 完成: 基值%.4f→终值%.4f, 耗时%.2fs, 偏差%+.2f%%, 判定:%s",
                name, baseRaw * ENERGY_RATIO, finalRaw * ENERGY_RATIO, actualSec, errorPercent, result.status))

    return result
end

-- ============================================================
--  【主业务流程】
-- ============================================================

local function runTest()
    if not TARGET_ENERGY_KWH and not TARGET_TIME_S then
        abort("配置错误：必须提供 TARGET_ENERGY_KWH 或 TARGET_TIME_S 之一，测试中止。")
        return
    end

    if TARGET_ENERGY_KWH and TARGET_TIME_S then
        log.warn("ACCURACY", "同时提供了电能和时间，以电能为准。")
    end

    local powerW = VOLTAGE_V * CURRENT_A
    if powerW <= 0 then
        abort("配置错误：功率为 0。")
        return
    end

    local targetEnergy = TARGET_ENERGY_KWH or ((powerW * TARGET_TIME_S) / 3600.0 / 1000.0)
    local deltaRaw = math.floor(targetEnergy / ENERGY_RATIO + 0.5)

    if deltaRaw < 1 then
        abort("目标电能小于 1 个最小刻度，无法测量。")
        return
    end

    local targetEnergyReal = deltaRaw * ENERGY_RATIO
    local targetTime = (targetEnergyReal * 3600.0 * 1000.0) / powerW

    log.info("ACCURACY", "========= 寄存器配置确认 =========")
    log.info("ACCURACY", string.format("首地址: 0x%04X, 尾地址: 0x%04X", START_REG, END_REG))
    log.info("ACCURACY", string.format("每路占用寄存器: %d 个 (即 %d 字节)", REG_COUNT_PER_CHANNEL, REG_COUNT_PER_CHANNEL * 2))
    log.info("ACCURACY", string.format("推算总寄存器数量: %d 个 (相当于 %d 字节)", ENERGY_REG_COUNT, ENERGY_REG_COUNT * 2))
    log.info("ACCURACY", string.format("数据符号类型: %s", IS_SIGNED and "有符号 (I32/I64)" or "无符号 (U32/U64)"))
    log.info("ACCURACY", string.format("电能倍率: %.4f", ENERGY_RATIO))
    log.info("ACCURACY", "==================================")

    for i = 2, CHANNEL_COUNT do
        local expected_addr = TEST_CHANNELS[1].reg_addr + (i - 1) * REG_COUNT_PER_CHANNEL
        if TEST_CHANNELS[i].reg_addr ~= expected_addr then
            abort(string.format(
                "配置错误：第%d路地址 0x%04X 与前一路不连续（按当前类型推导，每路应间隔%d个寄存器），测试中止。",
                i, TEST_CHANNELS[i].reg_addr, REG_COUNT_PER_CHANNEL))
            return
        end
    end

    if POLL_INTERVAL_MS >= RECV_TIMEOUT_MS then
        log.warn("ACCURACY", string.format(
            "配置警告：轮询周期 (%d ms) 大于等于接收超时 (%d ms)，可能导致连续发送抢占或误判超时。建议调小轮询周期或调大接收超时。",
            POLL_INTERVAL_MS, RECV_TIMEOUT_MS))
    end

    local timePerLsb = (ENERGY_RATIO * 3600.0 * 1000.0) / powerW
    local maxJumpWaitS = math.ceil(timePerLsb * 1.6) + 60

    log.info("ACCURACY", "========================================")
    log.info("ACCURACY", "多回路直流电能表精度测试开始")
    log.info("ACCURACY", string.format("电压 %.2f V, 电流 %.2f A, 功率 %.2f W", VOLTAGE_V, CURRENT_A, powerW))
    log.info("ACCURACY", string.format("目标电能: %.6f kWh (%d LSB), 理论耗时: %.2f 秒", targetEnergyReal, deltaRaw, targetTime))
    log.info("ACCURACY", string.format("容差: ±%.2f%%, 待测通道数: %d", TOLERANCE_PERCENT, CHANNEL_COUNT))
    log.info("ACCURACY", string.format("轮询周期: %d ms, 接收超时: %d ms, 跳变超时: %d s", POLL_INTERVAL_MS, RECV_TIMEOUT_MS, maxJumpWaitS))
    log.info("ACCURACY", "========================================")

    -- 串口预检
    log.info("ACCURACY", "正在请求暂停采样，准备串口预检...")
    sampler_paused = true
    sys.waitUntil("SAMPLER_PAUSED", 2000)
    sys.wait(100)

    log.info("ACCURACY", "正在进行串口通信预检...")
    local preCheckOk = false

    while sys.waitUntil("UART_DATA", 10) do end
    local checkFrame = string.char(
        MODBUS_SLAVE_ID, 0x03,
        (ENERGY_START_REG >> 8) & 0xFF, ENERGY_START_REG & 0xFF,
        0x00, 0x02
    )
    checkFrame = checkFrame .. crc16_modbus(checkFrame)

    local sendOk, sendRes = pcall(function() return apiSend("uart", checkFrame) end)
    if sendOk and sendRes == true then
        local gotData = false
        local checkBuf = ""
        local timeoutMs = apiNowMs() + 1000
        while apiNowMs() < timeoutMs do
            local got, data = sys.waitUntil("UART_DATA", timeoutMs - apiNowMs())
            if got and data and #data > 0 then
                checkBuf = checkBuf .. data
                if #checkBuf >= 5 then
                    gotData = true
                    break
                end
            else
                break
            end
        end

        if gotData then
            log.info("ACCURACY", "串口通信预检成功（已收到从站回帧）。")
            preCheckOk = true
        else
            log.error("ACCURACY", "串口通信预检失败：已发送请求，但在 1 秒内未收到电表回复。")
            log.error("ACCURACY", "可能原因：串口未打开、波特率错误、从站地址不对、接线松动。")
        end
    else
        log.error("ACCURACY", "串口发送失败：串口可能未打开或被其他程序占用！")
    end

    if not preCheckOk then
        abort("串口通信异常，测试中止。请检查硬件连接后重试。")
        return
    end
    log.info("ACCURACY", "串口预检通过，进入倒计时准备阶段。")
    log.info("ACCURACY", "========================================")

    -- 倒计时
    if START_COUNTDOWN_S > 0 then
        log.info("ACCURACY", string.format("请注意：即将开始测试，请确保信号源（%.1fV / %.1fA）已稳定输出！", VOLTAGE_V, CURRENT_A))
        for i = START_COUNTDOWN_S, 1, -1 do
            log.info("ACCURACY", string.format("倒计时 %d 秒...", i))
            sys.wait(1000)
        end
    end

    -- 记录并打印真正的开始时刻（与结束时刻配对，便于对照耗时）
    local startClock = nowClock()
    log.info("ACCURACY", "倒计时结束，开始并发测试！")
    log.info("ACCURACY", "开始时间: " .. startClock)

    sampler_paused = false

    for i, ch in ipairs(TEST_CHANNELS) do
        sys.taskInit(function()
            sys.wait(20 + (i - 1) * 100)
            local ok, r = pcall(testSingleChannel, ch, targetEnergyReal, targetTime, deltaRaw, maxJumpWaitS, i)
            if not ok then
                log.error("ACCURACY", string.format("[%s] 判定协程异常: %s", ch.name, tostring(r)))
                r = { name = ch.name, idx = i, status = "异常", base = nil, final = nil, actualSec = 0, errorPercent = 0, msg = "任务崩溃" }
            end
            -- 该路「判定结束」的时刻：无论合格/不合格/异常/超时，都在这里记录
            r.doneMs = apiNowMs()
            sys.publish("CH_DONE", r)
        end)
    end

    local waitMs = math.floor(maxJumpWaitS * 1000) + math.floor(targetTime * 3 * 1000) + 60000
    local results = {}
    for i = 1, CHANNEL_COUNT do
        local got, r = sys.waitUntil("CH_DONE", waitMs)
        if got and r then
            results[#results + 1] = r
        else
            results[#results + 1] = { name = TEST_CHANNELS[i].name, idx = i, status = "超时", base = nil, final = nil, actualSec = 0, errorPercent = 0, msg = "未收到结果" }
        end
    end

    is_running = false

    table.sort(results, function(a, b) return a.idx < b.idx end)

    -- 测试完成时刻 = 最后一路判定出结果的瞬间（不是打印汇总、更不是气泡弹出的瞬间）
    local lastDoneMs = 0
    for _, r in ipairs(results) do
        if r.doneMs and r.doneMs > lastDoneMs then lastDoneMs = r.doneMs end
    end
    local finishClock = (lastDoneMs > 0) and eventClock(lastDoneMs) or nowClock()

    log.info("ACCURACY", "")
    log.info("ACCURACY", "======================================================================")
    log.info("ACCURACY", "                           测 试 结 果 汇 总")
    log.info("ACCURACY", "======================================================================")
    log.info("ACCURACY", " 通道   |  基值(kWh) |  终值(kWh) | 实际耗时(s) | 理论耗时(s) |  偏差(%)  |  判定")
    log.info("ACCURACY", "--------|------------|------------|-------------|-------------|-----------|--------")

    local passCount, failCount, otherCount = 0, 0, 0
    for _, r in ipairs(results) do
        if r.status == "合格" then passCount = passCount + 1
        elseif r.status == "不合格" then failCount = failCount + 1
        else otherCount = otherCount + 1 end

        local baseStr = r.base and string.format("%.4f", r.base * ENERGY_RATIO) or "-"
        local finalStr = r.final and string.format("%.4f", r.final * ENERGY_RATIO) or "-"
        local timeStr = (r.actualSec and r.actualSec > 0) and string.format("%.2f", r.actualSec) or "-"
        local errStr = (r.actualSec and r.actualSec > 0) and string.format("%+.2f%%", r.errorPercent) or "-"

        local msgSuffix = (r.msg and r.msg ~= "") and (" (" .. r.msg .. ")") or ""
        local statusStr = r.status .. msgSuffix

        log.info("ACCURACY", string.format("%s| %10s | %10s | %11s | %11.2f | %9s | %s",
            padStr(r.name, 8), baseStr, finalStr, timeStr, targetTime, errStr, statusStr))
    end

    log.info("ACCURACY", "======================================================================")
    log.info("ACCURACY", string.format(" 总计: %d 路, 合格: %d, 不合格: %d, 异常/超时: %d", CHANNEL_COUNT, passCount, failCount, otherCount))
    log.info("ACCURACY", " 开始时间: " .. startClock)
    log.info("ACCURACY", " 完成时间: " .. finishClock)
    log.info("ACCURACY", "======================================================================")

    writeFileLog(string.format("汇总: 共%d路, 合格%d, 不合格%d, 异常/超时%d, 完成时间%s",
        CHANNEL_COUNT, passCount, failCount, otherCount, finishClock))

    -- ============ 完成通知（apiNotify，仅用 emoji 前缀区分） ============
    -- 正文里带「事件发生时间」：气泡即使晚一点弹出，也能看出真实的完成时刻
    local summary = string.format("%d 路 · 合格 %d · 不合格 %d · 异常 %d",
        CHANNEL_COUNT, passCount, failCount, otherCount)
    local detail = string.format("目标 %.4f kWh / 理论 %.1f s / 容差 ±%.2f%%",
        targetEnergyReal, targetTime, TOLERANCE_PERCENT)
    local timeLine = "完成于 " .. finishClock

    if failCount > 0 or otherCount > 0 then
        apiNotify(NOTIFY_TITLE, "❌ 测试未通过：" .. summary .. "\n" .. timeLine .. "\n" .. detail)
    else
        apiNotify(NOTIFY_TITLE, "✅ 测试通过：" .. summary .. "\n" .. timeLine .. "\n" .. detail)
    end
end

-- ============================================================
--  【启动入口】
-- ============================================================

sys.taskInit(function()
    sys.wait(2000)
    local success, err = pcall(runTest)
    if not success then
        is_running = false
        log.error("ACCURACY", "脚本执行异常: " .. tostring(err))
        writeFileLog("脚本执行异常: " .. tostring(err))
        apiNotify(NOTIFY_TITLE, "❌ 脚本执行异常（" .. nowClock() .. "）：" .. tostring(err))
    end
end)
