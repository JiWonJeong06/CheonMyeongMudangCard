using Mudang.Core.Run;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 전투 결과 · 보상 화면 (전투 씬 안의 덮개). 성적 · 돈 · 옥구슬 + 캐릭터마다 3개 중 1개 (건너뛰기 가능).
    /// 캐릭터 한 줄 = Columns 아래 RewardColumn 오브젝트 하나 (씬에 3개를 미리 둠).
    /// 멀티: 각자 자기 캐릭터 것만 고름. 모두 고르면 지도로 넘어감.
    /// </summary>
    public class RewardScreen : MonoBehaviour
    {
        [SerializeField] TMP_Text headerText;
        [SerializeField] RewardColumn[] columns = new RewardColumn[3];
        [SerializeField] RewardOptionView optionPrefab;
        [Tooltip("지금은 쓰지 않음: 모두 고르면 자동으로 지도로 넘어감")]
        [SerializeField] Button continueButton;
        [SerializeField] TMP_Text messageText;
        [Tooltip("카드 보상 = 할머니, 장비 보상 = 아저씨 (전투 하나의 보상은 모두 같은 종류)")]
        [SerializeField] ShopKeeperView keeper;

        string shownKey; // 같은 보상이면 다시 만들지 않음 (손님 PC는 판 모습마다 새 객체라 등급 · 선택지로 비교)

        void OnEnable() => RunSession.Message += ShowMessage;
        void OnDisable() => RunSession.Message -= ShowMessage;

        void ShowMessage(string m) { if (messageText != null) messageText.text = m ?? ""; }

        public void Show(RunState run)
        {
            var r = run.Reward;
            if (r == null) return;
            gameObject.SetActive(true);
            continueButton.gameObject.SetActive(false);
            if (keeper != null)
            {
                int cards = 0, equips = 0;
                foreach (var list in r.Options) foreach (var o in list) { if (o.Card != null) cards++; else equips++; }
                keeper.Show(cards >= equips);
            }
            headerText.text = Texts.T("reward.01", r.Grade, r.Jade) + (r.JadeStolen > 0 ? Texts.T("reward.02", r.JadeStolen) : "") + Texts.T("reward.03", r.Cloth, r.Coins);

            string key = r.Grade + string.Join("|", r.Options.ConvertAll(o => string.Join(",", o.ConvertAll(x => x.Name))));
            bool rebuild = key != shownKey;
            shownKey = key;

            for (int i = 0; i < columns.Length; i++)
            {
                bool on = i < run.Party.Count;
                columns[i].gameObject.SetActive(on);
                if (!on) continue;
                int member = i;
                if (rebuild)
                    columns[i].Build(run.Party[i].Def.Name, r.Options[i], optionPrefab,
                        pick => RunSession.Do(RunCommand.TakeReward(member, pick)),
                        () => RunSession.Do(RunCommand.TakeReward(member, -1)));
                bool mine = RunSession.ControlsMember(i);
                columns[i].SetState(r.Done[i], mine, RunSession.SlotOwnerName(run.Party[i].Slot));
            }
        }
    }
}
