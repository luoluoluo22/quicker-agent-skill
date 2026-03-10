---
name: quicker-agent-skill
description: 作为 Agent 与本地 Quicker 环境进行异步跨进程双向通信的智能桥接中枢。允许 Agent 通过本地 JSON 临时文件投递通信协议，无缝拉起 Quicker 中枢动作以执行各类复杂的本地自动化任务（如微信发消息、OCR、文件操作等），并安全读取执行结果。
---

# Quicker 智能体通讯桥 (quicker-agent-skill)

## 架构说明 (Architecture)

本技能采用 **CLI + 文件轮询通信模式 (Option B)** 进行双向通信。
这是一种低开销、免配置的极简通信方案，特别适用于低频单次调用（如发微信、查结果等）场景。

### 通信流程：
1. **Agent 生成请求信封**: 在本地 `temp/` 目录下生成包含 `taskId`, `command`, `args` 等信息的 `.json` 协议文件。
2. **唤起中枢节点**: 通过 PowerShell 调用 `QuickerStarter.exe runaction:{动作ID}?param={JSON绝对路径}` 唤醒 Quicker 中的 C# 路由器。
3. **Quicker 路由执行**: Quicker 中枢读取请求，执行对应的子程序模块，并将结果写回同名的 `_result.json` 文件。
4. **Agent 轮询取信**: 读取执行结果回执并清理现场。

## 预留接口规范 (Protocols)

### 1. 通用请求规范 (`AgentReq_{UUID}.json`)
```json
{
    "taskId": "唯一任务识别码",
    "command": "WechatSend", // 要调用的业务方法名或子程序标识
    "args": {
        "targetUser": "张三",
        "message": "这份报表你看一下。"
    }
}
```

### 2. 通用响应规范 (`AgentRes_{UUID}.json`)
```json
{
    "taskId": "对应的任务识别码",
    "status": "Success", // 或 Error
    "data": { 
        "text": "执行成功的具体附加数据" 
    },
    "errorMsg": "" // 如有错误，则包含详情
}
```

## 待开发模块 (To-Do)
- [ ] 编写 Python/PowerShell 调用客户端基类脚本 (作为 Agent 调用端)
- [ ] 编写 Quicker 路由器（Agent Hub）C# 生成模板，注入具体的路由映射
