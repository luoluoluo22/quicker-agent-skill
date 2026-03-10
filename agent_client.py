import os
import sys
import json
import time
import subprocess
import uuid

class QuickerAgentClient:
    def __init__(self, action_id="3eebe8d9-0000-0000-0000-a9e4740b0001", temp_dir="temp"):
        """
        初始化 Quicker Agent 通信客户端。
        :param action_id: Quicker 中负责接收通信请求的 Agent_Hub 动作的 ID。
        :param temp_dir: 存放通信 JSON 的临时目录。
        """
        # 如果你没动过刚才构建的 QuickerAgentHub.json，它的固定内部 ID 就是 3eebe8d9-0000-0000-0000-a9e4740b0001
        self.action_id = action_id 
        self.temp_dir = os.path.abspath(temp_dir)
        
        # 确保 temp 目录存在
        if not os.path.exists(self.temp_dir):
            os.makedirs(self.temp_dir)
            
    def _call_quicker(self, payload: dict, timeout=120) -> dict:
        """
        核心调用机制：将指令作为参数传给 Quicker，并实时捕获 -c120 的标准输出回执。
        """
        task_id = payload.get("taskId", str(uuid.uuid4()))
        payload["taskId"] = task_id
        
        # 构造请求数据文件 (因为 JSON 包含引号，直接通过命令行传参在 Windows 下极易引发引号嵌套灾难)
        req_filename = f"AgentReq_{task_id}.json"
        req_path = os.path.join(self.temp_dir, req_filename)
        with open(req_path, "w", encoding="utf-8") as f:
            json.dump(payload, f, ensure_ascii=False)
        
        # 呼叫 Quicker 并等待同步返回结果 (-c 模式会等待动作结束并输出返回值)
        try:
            cmd = [
                r"C:\Program Files\Quicker\QuickerStarter.exe", 
                f"-c{timeout}", 
                f'runaction:{self.action_id}?{req_path}'
            ]
            
            raw_output = subprocess.check_output(cmd, stderr=subprocess.STDOUT, encoding='utf-8')
            
            # 解析返回的 JSON
            if not raw_output or not raw_output.strip():
                raise RuntimeError("Quicker 未返回任何内容。")
                
            response = json.loads(raw_output.strip())
            
        except subprocess.CalledProcessError as e:
            raise RuntimeError(f"调用 Quicker 失败 (ExitCode: {e.returncode}): {e.output}")
        except json.JSONDecodeError:
             raise RuntimeError(f"解析 Quicker 返回的 JSON 失败，原始内容:\n{raw_output}")
        finally:
            # 清理请求文件
            if os.path.exists(req_path):
                os.remove(req_path)
             
        # 抛出内部的 status / errorMsg
        if response.get("status") == "Error":
             raise RuntimeError(f"Quicker Hub 返回执行失败: {response.get('errorMsg')}")
             
        return response.get("data")

    # ==========================
    #       具体业务接口封装
    # ==========================

    def ping(self):
        return self._call_quicker({
            "command": "ping"
        })
        
    def get_clipboard(self):
        return self._call_quicker({
            "command": "getclipboard"
        })
        
    def set_clipboard(self, text: str):
        return self._call_quicker({
            "command": "setclipboard",
            "args": { "text": text }
        })

    def call_subprogram(self, sub_program_name: str, parameters: dict):
        return self._call_quicker({
            "command": "callsubprogram",
            "args": {
                "subProgramName": sub_program_name,
                "parameters": parameters
            }
        })

    def get_all_actions(self):
        return self._call_quicker({
            "command": "getallactions"
        })

    def find_action(self, query: str):
        """根据标题关键字查找动作 ID"""
        return self._call_quicker({
            "command": "findaction",
            "args": { "query": query }
        })

    def run_action(self, action_id: str, parameter: str = ""):
        """运行指定 ID 的动作"""
        return self._call_quicker({
            "command": "runaction",
            "args": { "actionId": action_id, "parameter": parameter }
        })

if __name__ == "__main__":
    print("=== 初始化 Quicker Agent Client ===")
    client = QuickerAgentClient()
    
    # ---------------- 1. Ping 测试 ----------------
    print("\n[测试 1] 向 Quicker 呼叫 Ping...")
    try:
        reply = client.ping()
        print(f"Quicker 回复: {reply} ✅")
    except Exception as e:
        print(f"❌ 失败: {e}")
        
    # ---------------- 2. 剪贴板测试 ----------------
    print("\n[测试 2] 获取你现在的系统剪贴板...")
    try:
        clip_content = client.get_clipboard()
        print(f"你复制的文本内容是:\n--------\n{clip_content}\n-------- ✅")
    except Exception as e:
        print(f"❌ 剪贴板失败: {e}")

    # ---------------- 3. 获取所有动作测试 ----------
    print("\n[测试 3] 获取所有 Quicker 动作列表...")
    try:
        actions_csv = client.get_all_actions()
        # 只打印前 5 行示例
        lines = actions_csv.strip().split('\n')
        print(f"成功获取到 {len(lines)-1} 个动作。前 5 个如下:")
        for line in lines[:6]:
            print(f"  {line}")
        print("... ✅")
    except Exception as e:
        print(f"❌ 获取动作失败: {e}")
        
    # ---------------- 3. 子程序调用（如 OCR） --------
    # print("\n[测试 3] 尝试调用子程序 OCR...")
    # 可以解除注释替换成本机有的图片去跑
    # ocr_res = client.call_subprogram("MyOcrSubProgram", {"imagePath": "F:\\Desktop\\PixPin_2026-03-10_11-34-29.png"})
    # print(ocr_res)
