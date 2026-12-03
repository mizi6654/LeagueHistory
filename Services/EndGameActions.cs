//using League.Clients;
//using Newtonsoft.Json;
//using System.Diagnostics;
//using System.Text;
//using static League.FormMain;

//namespace League.Services
//{
//    /// <summary>
//    /// 游戏结束后的跳过操作（点赞 + 结算界面）
//    /// </summary>
//    public class EndGameActions
//    {
//        private readonly LcuSession _lcuSession;

//        public EndGameActions(LcuSession lcuSession)
//        {
//            _lcuSession = lcuSession ?? throw new ArgumentNullException(nameof(lcuSession));
//        }

//        private async Task PostAsync(string endpoint, object? body = null)
//        {
//            try
//            {
//                var client = _lcuSession.Client;
//                if (client == null) return;

//                string jsonBody = body == null ? "{}" : JsonConvert.SerializeObject(body);
//                var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

//                var response = await client.PostAsync(endpoint, content);
//                Debug.WriteLine($"[LCU Post] {endpoint} -> {(int)response.StatusCode}");
//            }
//            catch (Exception ex)
//            {
//                Debug.WriteLine($"[EndGameActions Post] {endpoint} 异常: {ex.Message}");
//            }
//        }

//        /// <summary>
//        /// 跳过点赞界面
//        /// </summary>
//        public async Task SkipHonorAsync()
//        {
//            try
//            {
//                await PostAsync("/lol-honor-v2/v1/late-recognition/ack");
//                Debug.WriteLine("[EndGameActions] ✅ 已跳过点赞界面");
//            }
//            catch (Exception ex)
//            {
//                Debug.WriteLine($"[SkipHonor] 失败: {ex.Message}");
//            }
//        }

//        /// <summary>
//        /// 跳过结算统计界面
//        /// </summary>
//        public async Task DismissEndOfGameStatsAsync()
//        {
//            try
//            {
//                await PostAsync("/lol-end-of-game/v1/state/dismiss-stats");
//                await PostAsync("/lol-gameflow/v1/pre-end-game-transition");
//                Debug.WriteLine("[EndGameActions] ✅ 已跳过结算统计界面");
//            }
//            catch (Exception ex)
//            {
//                Debug.WriteLine($"[DismissEndOfGameStats] 失败: {ex.Message}");
//            }
//        }

//        /// <summary>
//        /// 游戏结束 → 直接回到对应模式大厅
//        /// </summary>
//        public async Task ReturnToSpecificLobbyAsync()
//        {
//            try
//            {
//                await Task.Delay(500);

//                if (!string.IsNullOrEmpty(Globals.CurrGameMod) && int.TryParse(Globals.CurrGameMod, out int queueId) && queueId > 0)
//                {
//                    await PostAsync("/lol-lobby/v2/lobby", new { queueId });
//                    Debug.WriteLine($"[EndGameActions] ✅ 返回指定模式大厅 queueId = {queueId}");
//                }
//                else
//                {
//                    await PostAsync("/lol-gameflow/v1/session/request-lobby");
//                    Debug.WriteLine("[EndGameActions] ⚠️ CurrGameMod为空，使用通用返回大厅");
//                }
//            }
//            catch (Exception ex)
//            {
//                Debug.WriteLine($"[ReturnToSpecificLobby] 异常: {ex.Message}");
//            }
//        }
//    }
//}

using League.Clients;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.Text;
using static League.FormMain;

namespace League.Services
{
    /// <summary>
    /// 游戏结束后的跳过操作（点赞 + 结算界面）+ 安全返回模式房间
    /// </summary>
    public class EndGameActions
    {
        private readonly LcuSession _lcuSession;

        public EndGameActions(LcuSession lcuSession)
        {
            _lcuSession = lcuSession ?? throw new ArgumentNullException(nameof(lcuSession));
        }

        private async Task PostAsync(string endpoint, object? body = null)
        {
            try
            {
                var client = _lcuSession.Client;
                if (client == null) return;

                string jsonBody = body == null ? "{}" : JsonConvert.SerializeObject(body);
                var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                var response = await client.PostAsync(endpoint, content);
                Debug.WriteLine($"[LCU Post] {endpoint} -> {(int)response.StatusCode}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[EndGameActions Post] {endpoint} 异常: {ex.Message}");
            }
        }

        /// <summary>
        /// 跳过点赞界面
        /// </summary>
        public async Task SkipHonorAsync()
        {
            try
            {
                await PostAsync("/lol-honor-v2/v1/late-recognition/ack");
                Debug.WriteLine("[EndGameActions] ✅ 已跳过点赞界面");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SkipHonor] 失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 跳过结算统计界面
        /// </summary>
        public async Task DismissEndOfGameStatsAsync()
        {
            try
            {
                await PostAsync("/lol-end-of-game/v1/state/dismiss-stats");
                await PostAsync("/lol-gameflow/v1/pre-end-game-transition");
                Debug.WriteLine("[EndGameActions] ✅ 已跳过结算统计界面");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DismissEndOfGameStats] 失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 检测当前是否处于组队状态（双排/多排）
        /// 有 2 人及以上成员即视为组队，避免创建新大厅导致退队
        /// </summary>
        private async Task<bool> IsInPartyAsync()
        {
            try
            {
                var client = _lcuSession.Client;
                if (client == null) return false;

                // 优先查当前 lobby
                var response = await client.GetAsync("/lol-lobby/v2/lobby");
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        var lobby = JObject.Parse(json);
                        var members = lobby["members"] as JArray;
                        if (members != null && members.Count >= 2)
                        {
                            Debug.WriteLine($"[EndGameActions] 检测到组队：lobby members={members.Count}");
                            return true;
                        }
                    }
                }

                // 兜底：查 party 信息（部分阶段 lobby 可能为空）
                var partyResp = await client.GetAsync("/lol-lobby/v2/party");
                if (partyResp.IsSuccessStatusCode)
                {
                    var partyJson = await partyResp.Content.ReadAsStringAsync();
                    if (!string.IsNullOrWhiteSpace(partyJson))
                    {
                        var party = JObject.Parse(partyJson);
                        var partyMembers = party["players"] as JArray
                                        ?? party["members"] as JArray;
                        if (partyMembers != null && partyMembers.Count >= 2)
                        {
                            Debug.WriteLine($"[EndGameActions] 检测到组队：party members={partyMembers.Count}");
                            return true;
                        }
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                // 检测失败时保守处理：当作“可能在组队”，避免误退队
                Debug.WriteLine($"[IsInPartyAsync] 检测异常，按组队处理: {ex.Message}");
                return true;
            }
        }

        /// <summary>
        /// 游戏结束 → 安全返回对应模式大厅
        /// - 组队时：绝不创建新大厅，只做 request-lobby（或直接跳过）
        /// - 单人时：创建指定 queueId 的大厅
        /// </summary>
        public async Task ReturnToSpecificLobbyAsync()
        {
            try
            {
                await Task.Delay(500);

                // 关键：组队保护
                bool inParty = await IsInPartyAsync();
                if (inParty)
                {
                    Debug.WriteLine("[EndGameActions] 当前处于组队状态，跳过创建新大厅，避免退队");

                    // 可选：仅请求回到大厅界面，不重建 lobby
                    // 若你希望组队时完全不动，把下面这行注释掉即可
                    await PostAsync("/lol-gameflow/v1/session/request-lobby");
                    return;
                }

                // 单人：按原逻辑返回指定模式
                if (!string.IsNullOrEmpty(Globals.CurrGameMod)
                    && int.TryParse(Globals.CurrGameMod, out int queueId)
                    && queueId > 0)
                {
                    await PostAsync("/lol-lobby/v2/lobby", new { queueId });
                    Debug.WriteLine($"[EndGameActions] ✅ 单人返回指定模式大厅 queueId = {queueId}");
                }
                else
                {
                    await PostAsync("/lol-gameflow/v1/session/request-lobby");
                    Debug.WriteLine("[EndGameActions] ⚠️ CurrGameMod 为空，使用通用返回大厅");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ReturnToSpecificLobby] 异常: {ex.Message}");
            }
        }
    }
}