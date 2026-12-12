using System;
using System.Collections.Generic;
using Mudang.Core.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 전투 결과 · 보상 화면 (전투 씬 안의 덮개). 성적 · 돈 · 옥구슬 + 캐릭터마다 3개 중 1개 (건너뛰기 가능).
    /// 캐릭터 한 줄 = Columns 아래 RewardColumn 오브젝트 하나 (씬에 3개를 미리 둠).
    /// </summary>
    public class RewardScreen : MonoBehaviour
    {
        [SerializeField] TMP_Text headerText;
        [SerializeField] RewardColumn[] columns = new RewardColumn[3];
        [SerializeField] RewardOptionView optionPrefab;
        [SerializeField] Button continueButton;
        [SerializeField] TMP_Text messageText;

        RunState run;
        Action onDone;

        void Awake() => continueButton.onClick.AddListener(() => onDone?.Invoke());

        public void Show(RunState run, Action done)
        {
            this.run = run;
            onDone = done;
            gameObject.SetActive(true);
            var r = run.Reward;
            headerText.text = $"성적 {r.Grade}   돈 +{r.Gold}" + (r.GoldStolen > 0 ? $" (도둑맞음 -{r.GoldStolen})" : "") + $"   옥구슬 +{r.Jade}";
            for (int i = 0; i < columns.Length; i++)
            {
                bool on = i < run.Party.Count;
                columns[i].gameObject.SetActive(on);
                if (!on) continue;
                int member = i;
                columns[i].Build(run.Party[i].Def.Name, r.Options[i], optionPrefab,
                    pick => Take(member, pick), () => Take(member, -1));
            }
            Refresh();
        }

        void Take(int member, int option)
        {
            var err = run.TakeReward(member, option);
            if (messageText != null) messageText.text = err ?? "";
            Refresh();
        }

        void Refresh()
        {
            var r = run.Reward;
            bool all = r == null || r.AllDone;
            for (int i = 0; i < columns.Length && i < run.Party.Count; i++)
                columns[i].SetDone(r == null || r.Done[i]);
            continueButton.gameObject.SetActive(all);
        }
    }
}
