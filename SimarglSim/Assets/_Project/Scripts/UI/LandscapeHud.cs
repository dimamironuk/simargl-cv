using Text = TMPro.TextMeshProUGUI;
using TMPro;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Simargl.Flight;

namespace Simargl.World
{
    [RequireComponent(typeof(Canvas)), DisallowMultipleComponent]
    public sealed partial class LandscapeHud : MonoBehaviour
    {
        [SerializeField] private string storageRoot = @"D:\Unity\SIMARGL\training";
        private static readonly Color Ink = new Color32(10, 18, 26, 231);
        private static readonly Color Glass = new Color32(10, 18, 26, 234);
        private static readonly Color Muted = new Color32(159,179,200,255);
        private static readonly Color Accent = new Color32(115,215,243,255);
        private static readonly Color Amber = new Color32(229,169,60,255);
        private static readonly Color Red = new Color32(242,109,102,255);
        private static readonly Color Line = new Color32(206,225,238,95);
        private static readonly Vector2 Top = Vector2.up;
        private readonly List<Button> controls = new List<Button>();
        private readonly List<GameObject> pages = new List<GameObject>();
        [SerializeField] private TMP_FontAsset bold, semiBold, medium, regular, monoMedium, monoRegular;
        public TMP_FontAsset MessageFont => medium;
        private Camera view;
        private RectTransform screen, menu, dialog, footer;
        private Text cancel, status, season, weather, viewpoint, telemetry, stats, question, explanation, accept, qualityText;
        private UnityAction confirmed;
        private Button qualityButton;
        private bool busy, failed, hasForest, showStats = true;
        private float elapsed;
        private int frames, quality;
        private static readonly string[] Modes = { "Баланс", "Швидкість", "Ультра", "Еталон" };
        private RectTransform analytics;

        private static T ComponentFor<T>(GameObject obj) where T : Component =>
            obj.TryGetComponent<T>(out var component) ? component : obj.AddComponent<T>();

        private RectTransform Box(Transform parent, string id, float x, float y, float w, float h, Color? color=null)
        {
            var r = (RectTransform)new GameObject(id,typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.pivot = r.anchorMin = r.anchorMax = Top;
            r.anchoredPosition = new Vector2(x,-y);
            r.sizeDelta = new Vector2(w,h);
            if (color.HasValue)
            {
                var image = ComponentFor<Image>(r.gameObject);
                image.sprite = LoadIcon("Solid");
                image.color = color.Value;
            }
            return r;
        }

        private static void Right(RectTransform r)
        {
            r.anchorMin = r.anchorMax = Vector2.one;
        }

        private Text Label(Transform parent, string text, float x, float y, float w, float h, int size,
            Color color, TextAlignmentOptions align=TextAlignmentOptions.Left, TMP_FontAsset face=null)
        {
            var t = ComponentFor<Text>(Box(parent,"Label",x,y,w,h).gameObject);
            t.font = face ? face : size >= 18 ? semiBold : size >= 15 ? medium : regular;
            t.enableWordWrapping = h >= 48 && w >= 200 && face != monoMedium;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.extraPadding = true;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.richText = t.raycastTarget = false;
            t.enableAutoSizing = true;
            t.fontSizeMax = size;
            t.fontSizeMin = Math.Min(size,11);
            t.text = text;
            return t;
        }

        internal static Sprite LoadIcon(string name)
        {
            var sprite = Resources.Load<Sprite>("UI/" + name);
            if (sprite && sprite.texture.filterMode != FilterMode.Bilinear)
                sprite.texture.filterMode = FilterMode.Bilinear;
            return sprite;
        }

        private Image Icon(RectTransform parent, string name, int x, int y, int size, Color color)
        {
            var icon = ComponentFor<Image>(Box(parent,"Icon",x,y,size,size).gameObject);
            icon.sprite = LoadIcon(name);
            icon.enabled = icon.sprite != null;
            icon.preserveAspect = true;
            icon.color = color;
            icon.raycastTarget = false;
            return icon;
        }

        private Button Bind(RectTransform r, UnityAction action, bool guarded = true)
        {
            var b = ComponentFor<Button>(r.gameObject);
            var image = r.GetComponent<Image>();
            if (image && !(image is LandscapeGlass))
            {
                image.sprite = LoadIcon("Button");
                image.type = Image.Type.Sliced;
            }
            b.targetGraphic = image;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = b.colors;
            colors.highlightedColor = new Color(1.7f,1.95f,2.1f,1);
            colors.selectedColor = new Color(2.05f,1.87f,1.45f,1);
            colors.pressedColor = new Color(.5f,.8f,.9f);
            b.colors = colors;
            b.onClick.AddListener(action);
            if (guarded) controls.Add(b);
            return b;
        }

        private Text Action(RectTransform page, string id, string caption, int x, int y, int w, UnityAction action,
            bool guarded=true, bool danger=false)
        {
            var r = Box(page,id,x,y,w,44,danger ? new Color32(117,49,49,255) : new Color32(35,61,75,246));
            Bind(r,action,guarded);
            return Label(r,caption,9,2,w-18,40,16,Color.white,TextAlignmentOptions.Center);
        }

        private readonly List<Button> rows = new List<Button>();
        private readonly List<Button> tabs = new List<Button>();
        private readonly List<Button> focusGroup = new List<Button>();
        private RectTransform currentPage;
        private Button returnFocus, beforeDialog;
        private Text restoreMenu;
        private int activeTab;

        private RectTransform Panel(Transform parent, string id, int x, int y, int width, int height, Color fill, Color edge)
        {
            var rect = Box(parent,id,x,y,width,height);
            var face = ComponentFor<LandscapeGlass>(rect.gameObject);
            face.color = fill;
            face.Style(edge,9);
            return rect;
        }

        private readonly List<(Text suffix, Text number, Image chevron)> rowLabels =
            new List<(Text, Text, Image)>();
        private int highlightedRow = -1;

        private void Row(string id, string name, string englishName, string detail, string symbol, UnityAction action)
        {
            int index = rows.Count;
            var row = Panel(menu,id,0,42+index*62,394,58,Glass,Line);
            rows.Add(Bind(row,action));
            Icon(row,symbol,22,12,34,Color.white);
            var number = Label(row,$"[{index+1:D2}]",70,0,47,58,15,Muted,face:monoMedium);
            var heading = Label(row,name,120,4,235,26,16,Color.white,face:semiBold);
            float start = Mathf.Min(275,126 + heading.GetPreferredValues(name).x);
            var suffix = Label(row,"\u002F\u002F  "+englishName,start,5,Mathf.Max(1,360-start),26,13,Muted);
            suffix.enableAutoSizing = true;
            suffix.fontSizeMin = 9;
            suffix.fontSizeMax = 13;
            Label(row,detail,120,29,236,22,13,Muted);
            var chevron = Icon(row,"Chevron",363,20,17,Muted);
            rowLabels.Add((suffix,number,chevron));
        }

        private void HighlightRow(int index)
        {
            if (highlightedRow == index) return;
            highlightedRow = index;
            for (int i = 0; i < rows.Count; i++)
            {
                bool selected = i == index;
                Highlight(rows[i].GetComponent<LandscapeGlass>(),selected);
                rowLabels[i].number.color = selected ? Amber : Muted;
                rowLabels[i].chevron.color = selected ? Amber : Muted;
            }
        }

        private RectTransform Page(string id, string caption)
        {
            var p = Panel(menu,id,409,42,365,320,Ink,Line);
            Label(p,caption,18,12,270,40,18,Color.white);
            Action(p,id+"Close","×",304,10,46,ClosePages);
            pages.Add(p.gameObject);
            p.gameObject.SetActive(false);
            return p;
        }

        private static void Focus(Button button)
        {
            if (Application.isPlaying && button && button.IsActive() && button.IsInteractable() &&
                EventSystem.current && !EventSystem.current.alreadySelecting)
                EventSystem.current.SetSelectedGameObject(button.gameObject);
        }

        private void SelectTab(int index)
        {
            activeTab = index;
            int page = currentPage ? pages.IndexOf(currentPage.gameObject) : 0;
            HighlightRow(index == 1 ? -1 : page);
            for (int i=0; i<tabs.Count; i++)
            {
                var face = tabs[i].GetComponent<LandscapeGlass>();
                face.color = i == index ? new Color32(54,75,89,240) : Glass;
                face.Style(i == index ? Muted : Line,8);
            }
        }

        private void ClosePages()
        {
            foreach (var p in pages) p.SetActive(false);
            currentPage = null;
            widgets.gameObject.SetActive(menu.gameObject.activeSelf);
            SelectTab(0);
            Focus(returnFocus);
        }

        private void Open(RectTransform page, int tab = 0)
        {
            bool show = currentPage != page || activeTab != tab;
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (selected && (!currentPage || !selected.transform.IsChildOf(currentPage)))
                returnFocus = selected.GetComponent<Button>();
            ClosePages();
            if (!show) return;
            currentPage = page;
            widgets.gameObject.SetActive(false);
            SelectTab(tab);
            if (tab==1 || tab==2) RequestScan();
            if (tab==2) RefreshModelChoices();
            page.gameObject.SetActive(true);
            var buttons = page.GetComponentsInChildren<Button>();
            Focus(buttons.Length>1 && buttons[1].name!="Clear" ? buttons[1] : buttons[0]);
        }

        private void ToggleMenu()
        {
            bool show = !menu.gameObject.activeSelf;
            ClosePages();
            menu.gameObject.SetActive(show);
            header.gameObject.SetActive(show);
            widgets.gameObject.SetActive(show);
            restoreMenu.transform.parent.gameObject.SetActive(!show);
            footer.gameObject.SetActive(show || showHud);
            Focus(show ? rows[0] : restoreMenu.GetComponentInParent<Button>());
        }

        private void Navigate(KeyCode key)
        {
            if (key==KeyCode.Escape)
            {
                if (previewing) { TogglePreview(); return; }
                if (dialog.gameObject.activeSelf) CloseDialog();
                else if (currentPage) ClosePages();
                else ToggleMenu();
                return;
            }
            if (!menu.gameObject.activeSelf && !dialog.gameObject.activeSelf) return;
            var selection = EventSystem.current.currentSelectedGameObject;
            var selected = selection ? selection.GetComponent<Button>() : null;
            focusGroup.Clear();
            if (dialog.gameObject.activeSelf) focusGroup.AddRange(dialog.GetComponentsInChildren<Button>());
            else if (currentPage) focusGroup.AddRange(currentPage.GetComponentsInChildren<Button>());
            else if (tabs.Contains(selected))
            {
                if (key==KeyCode.DownArrow) { Focus(rows[0]); return; }
                focusGroup.AddRange(tabs);
            }
            else
            {
                if ((key==KeyCode.UpArrow && selected==rows[0]) || key==KeyCode.RightArrow)
                {
                    Focus(tabs[activeTab]);
                    return;
                }
                focusGroup.AddRange(rows);
            }
            focusGroup.RemoveAll(b=>!b.IsInteractable());
            if (focusGroup.Count==0) return;
            int index = focusGroup.IndexOf(selected);
            int direction = key==KeyCode.UpArrow || key==KeyCode.LeftArrow ? -1 : 1;
            Focus(focusGroup[index<0 ? 0 : (index+direction+focusGroup.Count)%focusGroup.Count]);
        }

        private static readonly KeyCode[] Keys = {KeyCode.Escape,KeyCode.UpArrow,KeyCode.DownArrow,KeyCode.LeftArrow,KeyCode.RightArrow};

        private void RequestClear()
        {
            if (clearing || busy || IsRecording) return;
            Ask("Очистити обидві папки?", "Усі файли та підпапки в Photos і Videos буде видалено безповоротно.\n"+verifiedMediaRoot, ResetFolders);
        }

        private RectTransform header;

        private void BuildHeader()
        {
            header = Box(screen,"TopBar",0,0,0,83,Glass);
            header.anchorMax = Vector2.one;
            Box(header,"Rule",0,81,0,1,Line).anchorMax = Vector2.one;
            Icon(header,"Emblem",30,5,73,Color.white);
            var logo = Label(header,"SIMARGL",115,5,267,43,34,Color.white,face:bold);
            logo.characterSpacing = 4;
            Label(header,"TACTICAL UAV SIMULATOR      v2.4.0",116,47,279,20,13,Muted);
            var online = new Color32(125,249,158,255);
            Right(Icon(header,"Online",-382,28,27,online).rectTransform);
            Right(Label(header,"ONLINE",-356,0,68,82,14,online,face:monoMedium).rectTransform);
            Right(Icon(header,"Clock",-278,33,16,Muted).rectTransform);
            clock = Label(header,"",-257,0,139,82,14,Color.white,face:monoMedium);
            Right(clock.rectTransform);
            clock.text = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
            Right(Label(header,"NET: LOCAL",-102,0,97,82,13,Muted,face:monoRegular).rectTransform);
            Right(Box(header,"Separator",-288,30,1,22,Line));
            Right(Box(header,"Separator",-115,30,1,22,Line));
            restoreMenu = Action(screen,"ToggleMenu","Меню",30,20,105,ToggleMenu,false);
            restoreMenu.transform.parent.gameObject.SetActive(false);
        }

        private void Tab(string id, string text, UnityAction action)
        {
            var r = Panel(header,id,-201+134*tabs.Count,21,134,40,Glass,Line);
            r.anchorMin = r.anchorMax = new Vector2(.5f,1);
            tabs.Add(Bind(r,action));
            Icon(r,id=="SimulationTab" ? "Aircraft" : id=="AnalyticsTab" ? "Analytics" : "Layers",9,10,20,Accent);
            Label(r,text,32,2,94,36,16,Color.white,TextAlignmentOptions.Center);
        }

        private void BuildFooter()
        {
            footer = Box(screen,"Telemetry",0,0,0,63,Glass);
            footer.anchorMin = footer.pivot = Vector2.zero;
            footer.anchorMax = Vector2.right;
            Box(footer,"Rule",0,0,0,1,Line).anchorMax = Vector2.one;
            var enter = Panel(footer,"EnterKey",43,17,53,27,Ink,Muted);
            Label(enter,"ENTER",0,0,53,27,12,Color.white,TextAlignmentOptions.Center,monoRegular);
            Label(footer,"Вибрати",107,0,77,62,14,Color.white);
            Box(footer,"Separator",186,21,1,20,Line);
            var escape = Panel(footer,"EscapeKey",206,17,39,27,Ink,Muted);
            Label(escape,"ESC",0,0,39,27,12,Color.white,TextAlignmentOptions.Center,monoRegular);
            Label(footer,"Назад",256,0,90,62,14,Color.white);
            status = Label(footer,"",350,0,205,62,14,Muted,face:monoMedium);
            telemetry = Label(footer,"",570,0,466,62,14,Accent,face:monoMedium);
            stats = Label(footer,"",-216,0,182,62,14,Accent,TextAlignmentOptions.Right,monoMedium);
            Right(stats.rectTransform);
        }

        private readonly int[] volumeChoice = {2,1};
        private readonly int[][] amounts = { new[] {5,100,500,1000,5000}, new[] {5,15,30,50} };
        private readonly Text[] formatLabels = new Text[2];
        private readonly Text[] sizeLabels = new Text[5];
        private int format;
        private Text unit;
        private bool previewing;
        private SequenceRunner datasetRunner;
        private TMP_Dropdown modelDropdown;
        private ShapeBatch batch;
        private Button startButton;

        private bool stopRequested;

        private SpawnableCatalog catalog;
        private int catalogRevision;
        private readonly List<int> choicesByClass = new List<int>();
        private void RefreshModelChoices()
        {
            catalogRevision = catalog ? catalog.Revision : 0;
            modelDropdown.Hide();
            int previous = modelDropdown.value < choicesByClass.Count ? choicesByClass[modelDropdown.value] : -1;
            var choices = new List<string> { english ? "All models (Mix)" : "Всі моделі (Мікс)" };
            choicesByClass.Clear();
            choicesByClass.Add(-1);
            if (catalog)
            {
                foreach (var entry in catalog.Entries())
                {
                    if (!entry.Enabled) continue;
                    choices.Add(entry.LabelName);
                    choicesByClass.Add(entry.ClassId);
                }
            }
            int choice = choicesByClass.IndexOf(previous);
            if (modelCount) modelCount.text = (choices.Count-1).ToString();
            modelDropdown.ClearOptions();
            modelDropdown.AddOptions(choices);
            modelDropdown.SetValueWithoutNotify(Mathf.Clamp(choice,0,choices.Count-1));
            modelDropdown.RefreshShownValue();
        }

        private void BeginDataset()
        {
            if (busy || clearing || IsRecording || resetPending || dialog.gameObject.activeSelf) return;
            try
            {
                if (!catalog) throw new InvalidOperationException("Виберіть каталог на World.");
                RefreshModelChoices();
                batch = new ShapeBatch(MediaRoot,sizes[resolution],catalog.CheckedEntries(),choicesByClass[modelDropdown.value],
                    amounts[format][volumeChoice[format]],format==1);
                stopRequested = false;
                OpenCaptureOverlay();
                if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
                screen.gameObject.SetActive(false);
            }
            catch (Exception ex)
            {
                if (batch != null) FinishBatch(false,ex.Message);
                else Ask("Помилка запису",ex.Message,null);
            }
        }

        private void AdvanceBatch()
        {
            if (batch.Done == batch.Total) { FinishBatch(false); return; }
            if (stopRequested || Input.GetKeyDown(KeyCode.Escape)) { FinishBatch(true); return; }
            try { batch.Step(); RefreshCaptureOverlay(); }
            catch (Exception ex) { FinishBatch(false,ex.Message); }
        }

        private void FinishBatch(bool cancelled, string error = null)
        {
            var finished = batch;
            batch = null;
            if (capturePanel) Destroy(capturePanel.gameObject);
            try { finished.Dispose(); }
            catch (Exception ex) { error = error ?? ex.Message; }
            screen.gameObject.SetActive(true);
            Focus(startButton);
            RequestScan();
            string title = cancelled ? "Зупинено" : "Генерацію завершено";
            string summary = $"{finished.Done} / {finished.Total}\n{finished.Output}";
            if (error != null)
            {
                Ask("Помилка запису",error,null);
                Debug.LogError("[Shapes] " + error,this);
                return;
            }
            Debug.Log($"[Shapes] {title} {summary}",this);
            if (!cancelled) Ask(title,summary,null);
        }

        private TMP_Dropdown BuildModelDropdown(RectTransform panel)
        {
            var root = Box(panel,"ModelDropdown",24,150,506,35,new Color32(35,61,75,246));
            var dropdown = ComponentFor<TMP_Dropdown>(root.gameObject);
            dropdown.targetGraphic = root.GetComponent<Image>();
            dropdown.captionText = Label(root,"",12,0,465,35,15,Color.white);
            Icon(root,"Chevron",477,9,16,Color.white).rectTransform.localRotation = Quaternion.Euler(0,0,-90);
            var template = Box(root,"Template",0,35,506,210,Ink);
            var scroll = ComponentFor<ScrollRect>(template.gameObject);
            scroll.horizontal = false;
            var viewport = Box(template,"Viewport",0,0,506,210,Color.white);
            ComponentFor<Mask>(viewport.gameObject).showMaskGraphic = false;
            var content = Box(viewport,"Content",0,0,506,35);
            var item = Box(content,"Item",0,0,506,35,new Color32(35,61,75,255));
            var toggle = ComponentFor<Toggle>(item.gameObject);
            toggle.targetGraphic = item.GetComponent<Image>();
            toggle.graphic = Icon(item,"Check",6,9,17,Amber);
            dropdown.itemText = Label(item,"",31,0,457,35,15,Color.white);
            scroll.viewport = viewport;
            scroll.content = content;
            dropdown.template = template;
            template.gameObject.SetActive(false);
            return dropdown;
        }


        private Text MediaButton(RectTransform panel, string id, string text, int x, int y,
            int width, int height, string icon, UnityAction action, Color? color = null)
        {
            var rect = Panel(panel,id,x,y,width,height,Glass,Line);
            Bind(rect,action);
            if (icon == null)
                return Label(rect,text,0,0,width,height,16,Color.white,TextAlignmentOptions.Center,monoMedium);

            Color tint = color ?? Color.white;
            Icon(rect,icon,12,(height-22)/2,22,tint);
            var caption = Label(rect,text,39,0,width-46,height,16,tint,TextAlignmentOptions.Center);
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 11;
            caption.fontSizeMax = 16;
            return caption;
        }

        private static void Highlight(LandscapeGlass face, bool selected)
        {
            face.color = selected ? new Color32(74,51,14,244) : Glass;
            face.Style(selected ? Amber : Line,9,selected);
        }

        private void SetFormat(int index)
        {
            format = index;
            unit.text = index == 0 ? "кадрів" : "роликів";
            for (int i=0;i<formatLabels.Length;i++)
                Highlight(formatLabels[i].transform.parent.GetComponent<LandscapeGlass>(),i==index);
            int count = amounts[index].Length;
            float width = (506f-10*(count-1))/count;
            for (int i=0;i<sizeLabels.Length;i++)
            {
                var button = (RectTransform)sizeLabels[i].transform.parent;
                button.gameObject.SetActive(i<count);
                if (i>=count) continue;
                button.anchoredPosition = new Vector2(24+i*(width+10),-304);
                button.sizeDelta = sizeLabels[i].rectTransform.sizeDelta = new Vector2(width,39);
                sizeLabels[i].text = amounts[index][i].ToString();
                Highlight(button.GetComponent<LandscapeGlass>(),volumeChoice[index]==i);
            }
        }

        internal event UnityAction PreviewClosed;
        internal event UnityAction DaylightRequested;
        internal bool UsesSceneCamera => datasetRunner && datasetRunner.IsRunning;
        private bool IsRecording => batch != null || UsesSceneCamera;

        private void TogglePreview()
        {
            if (!previewing && EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            previewing = !previewing;
            screen.gameObject.SetActive(!previewing);
            if (!previewing)
            {
                PreviewClosed?.Invoke();
                Focus(currentPage.Find("Preview").GetComponent<Button>());
            }
        }

        private RectTransform BuildStorage()
        {
            var panel = Panel(menu,"Storage",409,-9,554,430,Ink,Line);
            pages.Add(panel.gameObject);
            Icon(panel,"Layers",23,14,25,Color.white);
            Label(panel,"ДАТАСЕТИ",72,0,133,52,21,Color.white);
            Label(panel,"\u002F\u002F   DATASET GENERATION",207,1,266,52,14,Muted);
            var close = Box(panel,"StorageClose",497,6,43,40,new Color(0,0,0,0));
            Bind(close,ClosePages);
            Label(close,"×",0,0,43,40,27,Color.white,TextAlignmentOptions.Center);
            Box(panel,"Rule",23,51,508,1,Line);
            Label(panel,"ЛОКАЛЬНЕ СХОВИЩЕ",24,58,181,28,18,Color.white);
            var check = Panel(panel,"CheckStorage",214,57,134,30,Glass,Accent);
            Bind(check,CheckStorage);
            AddFolderShortcut(panel);
            Label(check,"ПЕРЕВІРИТИ",0,0,134,30,13,Accent,TextAlignmentOptions.Center);
            var location = Panel(panel,"MediaFolder",24,91,506,41,Glass,Line);
            Icon(location,"Folder",14,10,21,Color.white);
            var path = Label(location,MediaRoot,47,0,344,41,14,Color.white);
            path.enableAutoSizing = true;
            path.fontSizeMin = 10;
            path.fontSizeMax = 14;
            storageSummary = Label(location,"…",399,0,94,41,14,Muted,TextAlignmentOptions.Right,monoMedium);
            Box(panel,"Rule",23,146,508,1,Line);
            modelDropdown = BuildModelDropdown(panel);
            Label(panel,"ФОРМАТ ДАНИХ",24,189,504,25,18,Color.white);
            formatLabels[0] = MediaButton(panel,"Photo","Фото (JPG + YOLO .txt)",24,216,249,41,"Camera",()=>SetFormat(0));
            formatLabels[1] = MediaButton(panel,"Video","Відео (MP4 + трекінг .txt)",281,216,249,41,"Video",()=>SetFormat(1));
            Box(panel,"Rule",23,265,508,1,Line);
            Label(panel,"ОБСЯГ",24,269,196,33,18,Color.white);
            unit = Label(panel,"",300,269,230,33,14,Muted,TextAlignmentOptions.Right);
            for (int i=0;i<sizeLabels.Length;i++)
            {
                int choice=i;
                sizeLabels[i] = MediaButton(panel,"Amount"+i,"",24,304,119,39,null,() =>
                {
                    volumeChoice[format] = choice;
                    SetFormat(format);
                });
            }
            SetFormat(0);
            var start = MediaButton(panel,"StartGeneration","СТАРТ ГЕНЕРАЦІЇ",24,360,249,46,"Play",BeginDataset);
            startButton = start.GetComponentInParent<Button>(true);
            Highlight(start.transform.parent.GetComponent<LandscapeGlass>(),true);
            var clear = MediaButton(panel,"Clear","ОЧИСТИТИ ДАТАСЕТ",281,360,249,46,"Trash",RequestClear,Red);
            var face = clear.transform.parent.GetComponent<LandscapeGlass>();
            face.Style(Red,9);
            face.color = new Color32(54,21,28,234);
            RefreshModelChoices();
            panel.gameObject.SetActive(false);
            return panel;
        }

        public void Build(UnityAction rebuild, UnityAction seasonChange, UnityAction weatherChange, UnityAction viewChange,
            UnityAction<int> setQuality, Camera camera)
        {
            if (screen) return;
            view = camera;
            var preview = FindObjectOfType<LandscapePreview>();
            catalog = preview ? preview.Catalog : null;
            datasetRunner = FindObjectOfType<SequenceRunner>(true);
            verifiedMediaRoot = DatasetPaths.RootPath;
            MediaRoot = verifiedMediaRoot;

            var previousLayout = transform.Find("Landscape UI");
            if (previousLayout)
            {
                previousLayout.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(previousLayout.gameObject);
                else DestroyImmediate(previousLayout.gameObject);
            }
            if (!regular || !semiBold || !medium || !bold || !monoRegular || !monoMedium) throw new InvalidOperationException("Missing HUD font assets.");
            screen = Box(transform,"Landscape UI",0,0,0,0);
            ComponentFor<LandscapeViewport>(screen.gameObject).Apply();
            BuildHeader();
            BuildFooter();
            menu = Box(screen,"Navigation",43,116,394,500);
            Panel(menu,"MenuHeading",0,-1,394,35,Glass,Line);
            Label(menu,"ГОЛОВНЕ МЕНЮ",12,3,169,27,18,Color.white);
            Label(menu,"\u002F\u002F     MAIN NAVIGATION",181,5,204,24,13,Muted);

            var models = Page("TrainingPanel","НАВЧАННЯ");
            Label(models,"Збережені файли моделей",18,64,329,30,16,Color.white);
            modelSummary = Label(models,"",18,100,329,30,16,Accent);
            modelFiles = Label(models,"",18,140,329,150,15,Muted);
            var practice = Page("PracticePanel","ПРАКТИКА");
            Label(practice,"ПКМ — огляд камерою\nHome — денна панорама\nESC — повернути меню",18,51,329,72,16,Muted);
            Action(practice,"PracticeView","Змінити ракурс",18,129,329,viewChange);
            Action(practice,"Daylight","Денна панорама",18,189,329,()=>DaylightRequested?.Invoke());
            var clean = Action(practice,"Preview","Чистий перегляд",18,249,329,TogglePreview);
            Icon((RectTransform)clean.transform.parent,"Viewfinder",14,11,22,Accent);
            var storage = BuildStorage();
            var hangar = Page("HangarPanel","АНГАР");
            Label(hangar,"Об’єкти ландшафту",18,65,329,32,17,Color.white);
            treeSummary = Label(hangar,"",18,108,329,98,15,Muted);
            Action(hangar,"ObjectView","Змінити ракурс",18,245,329,viewChange);
            var world = Page("EnvironmentPanel","СЕРЕДОВИЩЕ");
            season = Action(world,"Season","Сезон",18,70,329,seasonChange);
            weather = Action(world,"Weather","Погода",18,124,329,weatherChange);
            viewpoint = Action(world,"View","Ракурс",18,178,329,viewChange);
            var location = Action(world,"Rebuild","Нова локація",18,253,329,rebuild);
            Icon((RectTransform)location.transform.parent,"Location",14,11,22,Accent);
            var settings = Page("SettingsPanel","НАЛАШТУВАННЯ");
            BuildSettings(settings,setQuality);
            analytics = BuildAnalytics();
            BuildWidgets();
            Tab("SimulationTab","Симуляція",ClosePages);
            Tab("AnalyticsTab","Аналітика",()=>Open(analytics,1));
            Tab("DatasetsTab","Датасети",()=>Open(storage,2));
            Row("Training","НАВЧАННЯ","TRAIN","Збережені файли моделей","Training",()=>Open(models));
            Row("Practice","ПРАКТИКА","PRACTICE","Огляд ландшафту","Aircraft",()=>Open(practice));
            Row("Datasets","ДАТАСЕТИ","DATASETS","Фото, відео та сховище","Layers",()=>Open(storage,2));
            Row("Hangar","АНГАР","HANGAR","Об’єкти ландшафту","Hangar",()=>Open(hangar));
            Row("Environment","СЕРЕДОВИЩЕ","ENVIRONMENT","Локації, погода та умови","Terrain",()=>Open(world));
            Row("Settings","НАЛАШТУВАННЯ","SETTINGS","Система, графіка, керування","Settings",()=>Open(settings));
            Row("Quit","ВИХІД","EXIT","Завершити симуляцію","Exit",()=>Ask("Завершити сеанс?","Перегляд ландшафту буде закрито.",Quit));
            returnFocus = rows[0];
            SelectTab(0);
            dialog = Box(screen,"Confirmation",0,0,0,0,new Color(0,0,0,.69f));
            dialog.anchorMin = Vector2.zero;
            dialog.anchorMax = Vector2.one;
            var card = Box(dialog,"Dialog",0,0,548,255,new Color32(14,24,34,255));
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f,.5f);
            question = Label(card,"",22,12,505,42,21,Amber);
            explanation = Label(card,"",22,55,505,112,16,Color.white);
            cancel = Action(card,"Cancel","Скасувати",22,188,244,CloseDialog,false);
            accept = Action(card,"Confirm","Так",282,188,244,() =>
            {
                var callback = confirmed;
                CloseDialog();
                callback?.Invoke();
            },false,true);
            CloseDialog();
            ApplyPreferences();
        }

        private void Update()
        {
            if (batch != null) { AdvanceBatch(); return; }
            if (!screen || !dialog || IsRecording || clearing) return;
            if (modelDropdown && catalog && catalogRevision != catalog.Revision) RefreshModelChoices();
            if (resetPending && !ReadingStorage)
            {
                CloseDialog();
                ResetFolders();
            }
            if (scan != null && scan.IsCompleted) RefreshInventory();
            if (previewing && Input.GetKeyDown(KeyCode.Escape)) { TogglePreview(); return; }
            if (previewing && Input.GetKeyDown(KeyCode.Home)) { DaylightRequested?.Invoke(); return; }
            if (!previewing && EventSystem.current)
            {
                foreach (var key in Keys)
                    if (Input.GetKeyDown(key)) Navigate(key);
                if (!EventSystem.current.currentSelectedGameObject && !busy && !Input.GetMouseButton(0))
                {
                    if (dialog.gameObject.activeSelf) Focus(cancel.GetComponentInParent<Button>());
                    else if (currentPage) Focus(currentPage.GetComponentInChildren<Button>());
                    else if (menu.gameObject.activeSelf) Focus(rows[0]);
                }
            }
            if (view && Input.GetMouseButton(1) && EventSystem.current && !dialog.gameObject.activeSelf && !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
            {
                var angles = view.transform.eulerAngles;
                var pitch = Mathf.DeltaAngle(0f, angles.x) - Input.GetAxis("Mouse Y") * look;
                view.transform.rotation = Quaternion.Euler(Mathf.Clamp(pitch, -80f, 80f),
                    angles.y + Input.GetAxis("Mouse X") * look, 0f);
            }
            if (!currentPage && !previewing && menu.gameObject.activeSelf && EventSystem.current)
            {
                var selected = EventSystem.current.currentSelectedGameObject;
                if (selected && selected.transform.parent == menu)
                {
                    for (int i = 0; i < rows.Count; i++)
                        if (rows[i].gameObject == selected)
                        {
                            HighlightRow(i);
                            break;
                        }
                }
            }
            elapsed += Time.unscaledDeltaTime;
            frames++;
            if (elapsed < .25f) return;
            if (!busy && view && !string.IsNullOrEmpty(worldDescription)) UpdateTelemetry();
            stats.text = $"{frames/elapsed:0.0} FPS    /    {elapsed*1000/frames:0.0} ms";
            UpdateDashboard();
            elapsed = 0;
            frames = 0;
        }

        public void SetForestAvailable(bool available)
        {
            hasForest = available;
            qualityButton.interactable=!busy;
        }

        public void SetBusy(bool value)
        {
            busy = value;
            elapsed = 0;
            frames = 0;
            foreach (var b in controls) b.interactable = !value;
            if (busy) status.text = "Створення ландшафту…";
            status.gameObject.SetActive(busy || failed || counts);
            if (!busy && !currentPage && !dialog.gameObject.activeSelf) Focus(rows[0]);
        }

        private string worldDescription;

        internal void BindPreviewCamera(Camera camera)=>view=camera;

        private void UpdateTelemetry()
        {
            if(!view)return;
            var position = view.transform.position;
            telemetry.text = $"X {position.x:0}   Z {position.z:0}   ALT {position.y:0.0} м    /    {worldDescription}";
        }

        public void ShowWorld(string seasonName, string sky, string viewName, TerrainData data)
        {
            failed = false;
            season.text = "Сезон   /   "+seasonName;
            weather.text = "Погода   /   "+sky;
            viewpoint.text = "Камера   /   "+viewName;
            status.text = $"Дерев  {data.treeInstanceCount:N0}";
            treeSummary.text = $"{data.size.x:0} × {data.size.z:0} м\n{status.text}\nВидів  {data.treePrototypes.Length}";
            worldDescription = $"{seasonName} · {sky}";
            UpdateTelemetry();
        }

        public void SetError(string message)
        {
            failed = true;
            status.text = "Помилка. "+message;
            Ask("Помилка середовища",message,null);
        }

        private void Ask(string heading, string message, UnityAction callback)
        {
            if (EventSystem.current && EventSystem.current.currentSelectedGameObject)
                beforeDialog = EventSystem.current.currentSelectedGameObject.GetComponent<Button>();
            confirmed = callback;
            question.text = heading;
            explanation.text = message;
            accept.transform.parent.gameObject.SetActive(callback != null);
            cancel.text = callback == null ? "Закрити" : "Скасувати";
            dialog.gameObject.SetActive(true);
            Focus(cancel.GetComponentInParent<Button>());
        }

        private void CloseDialog()
        {
            resetPending = false;
            storageCheck?.Cancel();
            confirmed = null;
            dialog.gameObject.SetActive(false);
            Focus(beforeDialog);
        }

        private bool ReadingStorage => storageCheck != null || (scan != null && !scan.IsCompleted);

        private string verifiedMediaRoot;
        private bool clearing;
        private async void ResetFolders()
        {
            if (busy || IsRecording || clearing) return;

            if (ReadingStorage)
            {
                resetPending = true;
                Ask("Сховище","Завершується читання файлів. Закрийте вікно, щоб скасувати очищення.",null);
                return;
            }
            clearing = true;
            scan = null;
            refreshRequested = false;
            string media = MediaRoot;
            string expected = verifiedMediaRoot;
            Ask("Сховище","Очищення…",null);
            cancel.transform.parent.gameObject.SetActive(false);
            try
            {
                await System.Threading.Tasks.Task.Run(()=>FolderReset.ClearMedia(media,expected));
                if (!this) return;
                DisplayInventory(new Inventory { DatasetsReadable=true,Shapes=true });
                Ask("Сховище","Сховище порожнє",null);
            }
            catch (Exception error)
            {
                if (this) Ask("Помилка сховища",error.Message,null);
            }
            finally
            {
                clearing = false;
                if (this)
                {
                    cancel.transform.parent.gameObject.SetActive(true);
                    Focus(cancel.GetComponentInParent<Button>());
                    RequestScan();
                }
            }
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}

