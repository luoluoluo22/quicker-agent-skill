from agent_client import QuickerAgentClient
import time

def test_search_and_run():
    client = QuickerAgentClient()
    
    keyword = "下一首"
    print(f"正在搜索包含 '{keyword}' 的动作...")
    
    action_id = client.find_action(keyword)
    
    if action_id:
        print(f"找到动作 ID: {action_id}")
        print(f"准备运行动作...")
        res = client.run_action(action_id)
        print(f"运行指令发出: {res} ✅")
    else:
        print(f"没有找到包含 '{keyword}' 的动作。")

if __name__ == "__main__":
    test_search_and_run()
