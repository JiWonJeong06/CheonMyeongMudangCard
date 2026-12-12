using System.IO;
using Mudang.UI.Battle;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace Mudang.EditorTools
{
    /// <summary>
    /// 전투 화면의 「처음 뼈대」를 만든다: 한글 글꼴(TMP), 프리팹 3개, Battle 씬.
    /// 이미 있는 파일은 덮어쓰지 않는다 → 에디터에서 손본 것은 그대로 남는다.
    /// 다시 만들고 싶으면 그 파일을 지운 뒤 메뉴를 누르면 된다.
    /// </summary>
    public static class BattleScreenBuilder
    {
        const string FontDir = "Assets/Fonts";
        const string MainFontPath = FontDir + "/Galmuri11 SDF.asset";
        const string BodyFontPath = FontDir + "/Pretendard-Regular SDF.asset";
        const string PrefabDir = "Assets/Prefabs/UI";
        const string UnitPrefabPath = PrefabDir + "/UnitView.prefab";
        const string CardPrefabPath = PrefabDir + "/CardView.prefab";
        const string OrderPrefabPath = PrefabDir + "/TurnOrderItem.prefab";
        const string ScenePath = "Assets/Scenes/Battle.unity";

        static TMP_FontAsset font;

        // ---------------- 1. 글꼴 ----------------

        [MenuItem("Mudang/처음 설정/1. TMP 기본 리소스 가져오기")]
        public static void ImportTmpEssentials()
        {
            if (File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset")) { Debug.Log("[무당] TMP 기본 리소스가 이미 있음"); return; }
            var pkg = Path.GetFullPath("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage");
            AssetDatabase.ImportPackage(pkg, false);
            Debug.Log("[무당] TMP 기본 리소스를 가져왔어요");
        }

        [MenuItem("Mudang/처음 설정/2. 한글 글꼴 만들기")]
        public static void CreateFonts()
        {
            var main = MakeFontAsset(FontDir + "/Galmuri11.ttf", MainFontPath);
            var body = MakeFontAsset(FontDir + "/Pretendard-Regular.ttf", BodyFontPath);
            // 갈무리에 없는 글자는 Pretendard로
            if (main.fallbackFontAssetTable == null) main.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
            if (!main.fallbackFontAssetTable.Contains(body)) { main.fallbackFontAssetTable.Add(body); EditorUtility.SetDirty(main); }

            // TMP 기본 글꼴 = 갈무리11 (여기 하나만 바꾸면 새 글자 칸 기본 글꼴이 바뀜)
            var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset");
            if (settings != null)
            {
                var so = new SerializedObject(settings);
                so.FindProperty("m_defaultFontAsset").objectReferenceValue = main;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[무당] 한글 글꼴을 만들었어요");
        }

        static TMP_FontAsset MakeFontAsset(string ttfPath, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null) return existing;
            var ttf = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            var fa = TMP_FontAsset.CreateFontAsset(ttf, 48, 6, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            fa.name = Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(fa, assetPath);
            fa.atlasTextures[0].name = fa.name + " Atlas";
            AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            fa.material.name = fa.name + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            AssetDatabase.SaveAssets();
            return fa;
        }

        // ---------------- 2. 프리팹 · 씬 ----------------

        [MenuItem("Mudang/처음 설정/3. 전투 화면 뼈대 만들기 (있는 파일은 그대로)")]
        public static void BuildBattleScreen()
        {
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MainFontPath);
            Directory.CreateDirectory(PrefabDir);

            var unit = LoadOrMake(UnitPrefabPath, MakeUnitView);
            var card = LoadOrMake(CardPrefabPath, MakeCardView);
            var order = LoadOrMake(OrderPrefabPath, MakeTurnOrderItem);

            if (File.Exists(ScenePath)) { Debug.Log("[무당] Battle 씬이 이미 있어서 그대로 둠"); return; }
            MakeScene(unit.GetComponent<UnitView>(), card.GetComponent<CardView>(), order.GetComponent<TurnOrderItem>());
        }

        static GameObject LoadOrMake(string path, System.Func<GameObject> make)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            var go = make();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static GameObject MakeUnitView()
        {
            var root = Rect("UnitView", null, new Vector2(180, 300));
            var glow = Img("TargetGlow", root, new Vector2(196, 316), Vector2.zero, new Color(1f, 0.85f, 0.2f, 0.55f));
            var bg = Img("Panel", root, new Vector2(180, 300), Vector2.zero, new Color(0, 0, 0, 0.45f));
            var body = Img("Body", root, new Vector2(140, 120), new Vector2(0, 70), Color.gray);
            var name = Txt("Name", root, "이름", 22, new Vector2(170, 30), new Vector2(0, -8));
            var hpBack = Img("HpBack", root, new Vector2(160, 18), new Vector2(0, -36), new Color(0.2f, 0.05f, 0.05f));
            var hpFill = Img("HpFill", hpBack.transform, new Vector2(160, 18), Vector2.zero, new Color(0.85f, 0.2f, 0.2f));
            hpFill.type = Image.Type.Filled; hpFill.fillMethod = Image.FillMethod.Horizontal;
            hpFill.sprite = WhiteSprite();
            var hpText = Txt("HpText", root, "0 / 0", 16, new Vector2(170, 22), new Vector2(0, -36));
            var status = Txt("Status", root, "", 15, new Vector2(176, 40), new Vector2(0, -70));
            status.color = new Color(0.6f, 0.85f, 1f);
            var info = Txt("Info", root, "", 13, new Vector2(176, 70), new Vector2(0, -118));
            info.alignment = TextAlignmentOptions.Top;

            var intent = Img("Intent", root, new Vector2(150, 64), new Vector2(0, 190), new Color(0.35f, 0.15f, 0.35f));
            var intentText = Txt("IntentText", intent.transform, "?", 18, new Vector2(146, 60), Vector2.zero);
            var marker = Txt("TurnMarker", root, "▼ 차례", 22, new Vector2(170, 30), new Vector2(0, 240));
            marker.color = Color.yellow;

            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            var view = root.gameObject.AddComponent<UnitView>();
            Wire(view, ("body", body), ("nameText", name), ("hpFill", hpFill), ("hpText", hpText), ("statusText", status),
                ("infoText", info), ("intentRoot", intent.gameObject), ("intentText", intentText),
                ("turnMarker", marker.gameObject), ("targetGlow", glow), ("button", button));
            return root.gameObject;
        }

        static GameObject MakeCardView()
        {
            var root = Rect("CardView", null, new Vector2(180, 250));
            root.gameObject.AddComponent<LayoutElement>().preferredWidth = 180;
            var group = root.gameObject.AddComponent<CanvasGroup>();
            var frame = Img("Frame", root, new Vector2(180, 250), Vector2.zero, Color.white);
            var inner = Img("Inner", frame.transform, new Vector2(168, 238), Vector2.zero, new Color(0.13f, 0.12f, 0.16f));
            var cost = Txt("Cost", frame.transform, "1", 30, new Vector2(40, 40), new Vector2(-66, 100));
            cost.color = new Color(0.5f, 0.8f, 1f);
            var name = Txt("Name", frame.transform, "카드 이름", 20, new Vector2(120, 34), new Vector2(14, 100));
            var art = Img("ArtSlot", frame.transform, new Vector2(150, 70), new Vector2(0, 45), new Color(1, 1, 1, 0.06f));
            var type = Txt("Type", frame.transform, "공격 · 선두", 14, new Vector2(160, 22), new Vector2(0, -2));
            type.color = new Color(0.8f, 0.8f, 0.8f);
            var body = Txt("Body", frame.transform, "효과", 15, new Vector2(156, 100), new Vector2(0, -66));
            body.alignment = TextAlignmentOptions.Top;
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = inner;
            var view = root.gameObject.AddComponent<CardView>();
            Wire(view, ("frame", frame), ("costText", cost), ("nameText", name), ("typeText", type), ("bodyText", body),
                ("button", button), ("group", group));
            return root.gameObject;
        }

        static GameObject MakeTurnOrderItem()
        {
            var root = Rect("TurnOrderItem", null, new Vector2(110, 70));
            root.gameObject.AddComponent<LayoutElement>().preferredWidth = 110;
            var bg = root.gameObject.AddComponent<Image>();
            var outline = root.gameObject.AddComponent<Outline>();
            outline.effectDistance = new Vector2(3, -3);
            var label = Txt("Label", root, "이름", 16, new Vector2(106, 66), Vector2.zero);
            var item = root.gameObject.AddComponent<TurnOrderItem>();
            Wire(item, ("background", bg), ("label", label), ("outline", outline));
            return root.gameObject;
        }

        static void MakeScene(UnitView unit, CardView card, TurnOrderItem order)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera", typeof(Camera));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.1f, 0.13f);
            cam.orthographic = true;

            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var canvas = (RectTransform)canvasGo.transform;

            // 자리: 아군은 왼쪽(앞 = 가운데 쪽), 적은 오른쪽(앞줄 = 가운데 쪽)
            var slots = Rect("Slots", canvas, new Vector2(1920, 1080));
            var allyFront = Rect("Ally_Front", slots, new Vector2(10, 10), new Vector2(-300, 20));
            var allyMid = Rect("Ally_Middle", slots, new Vector2(10, 10), new Vector2(-490, 20));
            var allyBack = Rect("Ally_Back", slots, new Vector2(10, 10), new Vector2(-680, 20));
            var enemyF1 = Rect("Enemy_Front1", slots, new Vector2(10, 10), new Vector2(300, 20));
            var enemyF2 = Rect("Enemy_Front2", slots, new Vector2(10, 10), new Vector2(490, 20));
            var enemyB1 = Rect("Enemy_Back1", slots, new Vector2(10, 10), new Vector2(680, 20));
            var enemyB2 = Rect("Enemy_Back2", slots, new Vector2(10, 10), new Vector2(870, 20));

            // 위: 바퀴 · 행동 순서표
            var round = Txt("RoundText", canvas, "1번째 바퀴", 28, new Vector2(300, 40), Vector2.zero);
            Anchor(round.rectTransform, new Vector2(0, 1), new Vector2(170, -36));
            var orderArea = Rect("TurnOrder", canvas, new Vector2(1300, 80));
            Anchor(orderArea, new Vector2(0.5f, 1), new Vector2(60, -50));
            var hl = orderArea.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8; hl.childAlignment = TextAnchor.MiddleCenter; hl.childControlWidth = false; hl.childControlHeight = false;
            hl.childForceExpandWidth = false;

            var log = Txt("Log", canvas, "", 16, new Vector2(620, 230), Vector2.zero);
            log.alignment = TextAlignmentOptions.TopLeft;
            log.color = new Color(0.75f, 0.75f, 0.75f);
            Anchor(log.rectTransform, new Vector2(0, 1), new Vector2(340, -215));

            // 아래: 손패 · 에너지 · 차례 끝 · 안내
            var hand = Rect("Hand", canvas, new Vector2(1300, 260));
            Anchor(hand, new Vector2(0.5f, 0), new Vector2(0, 150));
            var hh = hand.gameObject.AddComponent<HorizontalLayoutGroup>();
            hh.spacing = 10; hh.childAlignment = TextAnchor.MiddleCenter; hh.childControlWidth = false; hh.childControlHeight = false;
            hh.childForceExpandWidth = false;

            var energy = Txt("EnergyText", canvas, "에너지", 30, new Vector2(300, 100), Vector2.zero);
            Anchor(energy.rectTransform, new Vector2(0, 0), new Vector2(180, 150));
            var prompt = Txt("PromptText", canvas, "", 24, new Vector2(1200, 40), Vector2.zero);
            prompt.color = new Color(1f, 0.9f, 0.5f);
            Anchor(prompt.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 310));

            var endBtn = Img("EndTurnButton", canvas, new Vector2(220, 80), Vector2.zero, new Color(0.55f, 0.35f, 0.15f));
            Anchor(endBtn.rectTransform, new Vector2(1, 0), new Vector2(-150, 160));
            var endButton = endBtn.gameObject.AddComponent<Button>();
            Txt("Label", endBtn.transform, "차례 끝", 28, new Vector2(210, 70), Vector2.zero);

            // 결과
            var result = Img("ResultPanel", canvas, new Vector2(1920, 1080), Vector2.zero, new Color(0, 0, 0, 0.7f));
            var resultText = Txt("ResultText", result.transform, "승리!", 56, new Vector2(800, 200), new Vector2(0, 60));
            var restart = Img("RestartButton", result.transform, new Vector2(260, 80), new Vector2(0, -120), new Color(0.2f, 0.45f, 0.3f));
            var restartButton = restart.gameObject.AddComponent<Button>();
            Txt("Label", restart.transform, "다시 싸우기", 28, new Vector2(250, 70), Vector2.zero);
            result.gameObject.SetActive(false);

            var screen = new GameObject("BattleScreen").AddComponent<BattleScreen>();
            var so = new SerializedObject(screen);
            SetArray(so, "allySlots", allyFront, allyMid, allyBack);
            SetArray(so, "enemyFrontSlots", enemyF1, enemyF2);
            SetArray(so, "enemyBackSlots", enemyB1, enemyB2);
            so.ApplyModifiedPropertiesWithoutUndo();
            Wire(screen, ("handArea", hand), ("turnOrderArea", orderArea), ("unitViewPrefab", unit), ("cardViewPrefab", card),
                ("turnOrderItemPrefab", order), ("roundText", round), ("energyText", energy), ("promptText", prompt),
                ("logText", log), ("endTurnButton", endButton), ("resultPanel", result.gameObject), ("resultText", resultText),
                ("restartButton", restartButton));

            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == ScenePath)) list.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[무당] Battle 씬을 만들었어요: " + ScenePath);
        }

        // ---------------- 도우미 ----------------

        static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2? pos = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            if (parent != null) rt.SetParent(parent, false);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos ?? Vector2.zero;
            return rt;
        }

        static Image Img(string name, Transform parent, Vector2 size, Vector2 pos, Color color)
        {
            var rt = Rect(name, parent, size, pos);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        static TextMeshProUGUI Txt(string name, Transform parent, string text, float sizePt, Vector2 size, Vector2 pos)
        {
            var rt = Rect(name, parent, size, pos);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text;
            t.fontSize = sizePt;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }

        static void Anchor(RectTransform rt, Vector2 anchor, Vector2 pos)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = pos;
        }

        static Sprite WhiteSprite() => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        static void Wire(Object target, params (string field, Object value)[] pairs)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in pairs)
            {
                var p = so.FindProperty(field);
                if (p == null) { Debug.LogError($"[무당] {target.GetType().Name}에 {field} 칸이 없음"); continue; }
                p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(SerializedObject so, string field, params Object[] values)
        {
            var p = so.FindProperty(field);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
