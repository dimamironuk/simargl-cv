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
        private static readonly Color Glass = new Color32(12, 23, 32, 202);
        private static readonly Color Muted = new Color32(188,201,209,255);
        private static readonly Color Accent = new Color32(115,215,243,255);
        private static readonly Color Amber = new Color32(229,169,60,255);
        private static readonly Color Red = new Color32(242,109,102,255);
        private static readonly Color Line = new Color32(206,225,238,95);
        private static readonly Vector2 Top = Vector2.up;
        private readonly List<Button> controls = new List<Button>();
        private readonly List<GameObject> pages = new List<GameObject>();
        private Font font;
        private Camera view;
        private RectTransform screen, menu, dialog, footer;
        private Text cancel, status, season, weather, viewpoint, telemetry, stats, question, explanation, accept, qualityText;
        private UnityAction confirmed;
        private Button qualityButton;
        private bool busy, failed, hasForest, showStats = true;
        private float elapsed;
        private int frames, quality;
        private static readonly string[] Modes = { "Баланс", "Швидкість", "Повна геометрія" };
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
            if (color.HasValue) ComponentFor<Image>(r.gameObject).color = color.Value;
            return r;
        }

        private static void Right(RectTransform r)
        {
            r.anchorMin = r.anchorMax = Vector2.one;
        }

        private Text Label(Transform parent, string text, float x, float y, float w, float h, int size,
            Color color, TextAnchor align=TextAnchor.MiddleLeft)
        {
            var t = ComponentFor<Text>(Box(parent,"Label",x,y,w,h).gameObject);
            t.font = font;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.supportRichText = t.raycastTarget = false;
            t.text = text;
            return t;
        }

        private void Icon(RectTransform parent, int symbol, int x, int y, int size, Color color)
        {
            var icon = ComponentFor<LandscapeGlyph>(Box(parent,"Icon",x,y,size,size).gameObject);
            icon.Symbol = symbol;
            icon.color = color;
            icon.raycastTarget = false;
        }

        private Button Bind(RectTransform r, UnityAction action, bool guarded = true)
        {
            var b = ComponentFor<Button>(r.gameObject);
            b.targetGraphic = r.GetComponent<Image>();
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
            return Label(r,caption,4,0,w-8,44,16,Color.white,TextAnchor.MiddleCenter);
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

        private void Row(string id, string name, string englishName, string detail, Color accent, UnityAction action)
        {
            int index = rows.Count;
            var r = Panel(menu,id,0,42+index*62,370,57,Glass,Line);
            rows.Add(Bind(r,action));
            var stripe = Box(r,"Stripe",1,4,5,49,accent);
            stripe.GetComponent<Image>().raycastTarget = false;
            Icon(r,index==2 ? 9 : index+1,18,12,33,Color.white);
            Label(r,"[0"+(index+1)+"]",73,0,48,57,16,accent);
            var heading = Label(r,name,134,5,205,25,16,Color.white);
            var suffix = Label(r,"//  "+englishName,134+heading.preferredWidth+7,6,106,24,11,Muted);
            suffix.gameObject.SetActive(!english);
            rowTitles.Add((heading,suffix));
            Label(r,detail,134,30,211,21,12,Muted);
            Icon(r,8,343,20,17,accent);
        }

        private readonly List<(Text heading,Text suffix)> rowTitles = new List<(Text,Text)>();

        private RectTransform Page(string id, string caption)
        {
            var p = Panel(menu,id,385,42,365,320,Ink,Line);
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
            for (int i=0;i<rows.Count;i++)
            {
                bool active = (currentPage && i<6 && pages[i]==currentPage.gameObject) ||
                    (!currentPage && index==0 && i==0);
                var face = rows[i].GetComponent<LandscapeGlass>();
                Highlight(face,active);
                face.transform.Find("Stripe").GetComponent<Image>().color = active ? Amber :
                    i==1 ? Accent : i==6 ? Red : Muted;
            }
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
            Ask("Очистити обидві папки?", "Перемістити Photos і Videos до архіву GeneratedDatasetsArchive та створити порожні папки?", ResetFolders);
        }

        private RectTransform header;

        private void BuildHeader()
        {
            header = Box(screen,"TopBar",0,0,0,83,Glass);
            header.anchorMax = Vector2.one;
            Box(header,"Rule",0,81,0,1,Line).anchorMax = Vector2.one;
            Icon(header,0,30,7,67,Color.white);
            var logo = Label(header,"S I M A R G L",111,14,255,35,26,Color.white);
            logo.fontStyle = FontStyle.Bold;
            Label(header,"TACTICAL UAV SIMULATOR      v2.4.0",112,47,260,20,12,Muted);
            Right(Label(header,"●   ONLINE",-365,0,95,82,14,new Color32(125,249,158,255)).rectTransform);
            clock = Label(header,"",-268,0,164,82,13,Color.white);
            Right(clock.rectTransform);
            clock.text = DateTime.Now.ToString("dd.MM.yyyy   HH:mm");
            Right(Label(header,"NET: LOCAL",-116,0,98,82,13,Muted).rectTransform);
            Right(Box(header,"Separator",-283,30,1,22,Line));
            Right(Box(header,"Separator",-131,30,1,22,Line));
            restoreMenu = Action(screen,"ToggleMenu","Меню",30,20,105,ToggleMenu,false);
            restoreMenu.transform.parent.gameObject.SetActive(false);
        }

        private void Tab(string id, string text, UnityAction action)
        {
            var r = Panel(header,id,-201+134*tabs.Count,21,134,40,Glass,Line);
            r.anchorMin = r.anchorMax = new Vector2(.5f,1);
            tabs.Add(Bind(r,action));
            Label(r,text,0,0,134,40,16,Color.white,TextAnchor.MiddleCenter);
        }

        private void BuildFooter()
        {
            footer = Box(screen,"Telemetry",0,0,0,63,Glass);
            footer.anchorMin = footer.pivot = Vector2.zero;
            footer.anchorMax = Vector2.right;
            Box(footer,"Rule",0,0,0,1,Line).anchorMax = Vector2.one;
            Label(footer,"[ ENTER ]   Вибрати       |       [ ESC ]   Назад",42,0,370,62,14,Color.white);
            status = Label(footer,"",370,0,245,62,13,Muted);
            telemetry = Label(footer,"",620,0,370,62,13,Muted);
            stats = Label(footer,"",-216,0,182,62,14,Accent,TextAnchor.MiddleRight);
            Right(stats.rectTransform);
        }

        private readonly int[] volumeChoice = {1,1};
        private readonly int[][] amounts = { new[] {100,500,1000,5000}, new[] {5,15,30,50} };
        private readonly Text[] formatLabels = new Text[2];
        private readonly Text[] sizeLabels = new Text[4];
        private int format;
        private Text unit;
        private bool previewing;
        private SequenceRunner datasetRunner;
        private Dropdown modelDropdown;
        private int[] modelIds = Array.Empty<int>();

        private void ResolveDatasetRunner()
        {
            if (!datasetRunner) datasetRunner = FindObjectOfType<SequenceRunner>(true);
            if (!datasetRunner)
            {
                var generator = FindObjectOfType<ForestTerrainGenerator>();
                if (generator) datasetRunner = generator.gameObject.AddComponent<SequenceRunner>();
            }
        }

        private void RefreshModelChoices()
        {
            ResolveDatasetRunner();
            modelIds = datasetRunner ? datasetRunner.AvailableClasses() : Array.Empty<int>();
            var items = new List<string> { "Всі моделі (Мікс)" };
            foreach (int id in modelIds) items.Add($"Модель {id+1:D2} (Class {id})");
            int previous = modelDropdown.value;
            modelDropdown.ClearOptions();
            modelDropdown.AddOptions(items);
            modelDropdown.value = Mathf.Clamp(previous,0,items.Count-1);
            modelDropdown.RefreshShownValue();
            modelDropdown.interactable = modelIds.Length>0 && !busy;
        }

        private void BeginDataset()
        {
            if (busy) return;
            RefreshModelChoices();
            if (!datasetRunner || modelIds.Length == 0)
            {
                Ask("Префаби не налаштовано", "Налаштуйте AirborneObjectPool через Inspector або меню SIMARGL / Build Airborne Prefabs.", null);
                return;
            }
            int id = modelDropdown.value == 0 ? -1 : modelIds[modelDropdown.value-1];
            datasetRunner.captureWidth = sizes[resolution].x;
            datasetRunner.captureHeight = sizes[resolution].y;
            datasetRunner.Finished -= OnDatasetFinished;
            datasetRunner.Finished += OnDatasetFinished;
            if (!datasetRunner.StartGeneration(format == 1,amounts[format][volumeChoice[format]],id,view))
            {
                datasetRunner.Finished -= OnDatasetFinished;
                Ask("Помилка запису",datasetRunner.LastError ?? "Запис вже виконується.",null);
            }
        }

        private void OnDatasetFinished()
        {
            if (datasetRunner) datasetRunner.Finished -= OnDatasetFinished;
            RequestScan();
            if (datasetRunner && !string.IsNullOrEmpty(datasetRunner.LastError)) Ask("Помилка запису",datasetRunner.LastError,null);
        }

        private Dropdown BuildModelDropdown(RectTransform panel)
        {
            var root = Box(panel,"ModelDropdown",24,150,506,35,new Color32(35,61,75,246));
            var dropdown = ComponentFor<Dropdown>(root.gameObject);
            dropdown.targetGraphic = root.GetComponent<Image>();
            dropdown.captionText = Label(root,"",12,0,465,35,15,Color.white);
            Label(root,"▼",470,0,30,35,15,Color.white,TextAnchor.MiddleCenter);
            var template = Box(root,"Template",0,35,506,120,Ink);
            var scroll = ComponentFor<ScrollRect>(template.gameObject);
            scroll.horizontal = false;
            var viewport = Box(template,"Viewport",0,0,506,120,Color.white);
            ComponentFor<Mask>(viewport.gameObject).showMaskGraphic = false;
            var content = Box(viewport,"Content",0,0,506,35);
            var item = Box(content,"Item",0,0,506,35,new Color32(35,61,75,255));
            var toggle = ComponentFor<Toggle>(item.gameObject);
            toggle.targetGraphic = item.GetComponent<Image>();
            var check = Box(item,"Check",4,5,4,25,Amber);
            toggle.graphic = check.GetComponent<Image>();
            dropdown.itemText = Label(item,"",15,0,475,35,15,Color.white);
            scroll.viewport = viewport;
            scroll.content = content;
            dropdown.template = template;
            template.gameObject.SetActive(false);
            return dropdown;
        }


        private Text MediaButton(RectTransform panel, string id, string text, int x, int y,
            int width, int height, int icon, UnityAction action)
        {
            var rect = Panel(panel,id,x,y,width,height,Glass,Line);
            Bind(rect,action);
            if (icon>0) Icon(rect,icon,14,(height-22)/2,22,Color.white);
            int pad = icon>0 ? 26 : 0;
            return Label(rect,text,pad,0,width-pad,height,icon>0 ? 15 : 17,Color.white,TextAnchor.MiddleCenter);
        }

        private static void Highlight(LandscapeGlass face, bool selected)
        {
            face.color = selected ? new Color32(94,63,12,232) : Glass;
            face.Style(selected ? Amber : Line,9);
        }

        private void SetFormat(int index)
        {
            format = index;
            unit.text = index == 0 ? "кадрів" : "роликів";
            for (int i=0;i<formatLabels.Length;i++)
                Highlight(formatLabels[i].transform.parent.GetComponent<LandscapeGlass>(),i==index);
            for (int i=0;i<sizeLabels.Length;i++)
            {
                sizeLabels[i].text = amounts[index][i].ToString();
                Highlight(sizeLabels[i].transform.parent.GetComponent<LandscapeGlass>(),volumeChoice[index]==i);
            }
        }

        private void TogglePreview()
        {
            if (!previewing && EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            previewing = !previewing;
            screen.gameObject.SetActive(!previewing);
            if (!previewing) Focus(currentPage.Find("Preview").GetComponent<Button>());
        }

        private RectTransform BuildStorage()
        {
            var panel = Panel(menu,"Storage",385,-9,554,430,Ink,Line);
            pages.Add(panel.gameObject);
            Icon(panel,9,23,14,25,Color.white);
            Label(panel,"ДАТАСЕТИ",72,0,133,52,21,Color.white);
            Label(panel,"//   DATASET GENERATION",207,1,266,52,15,Muted);
            var close = Box(panel,"StorageClose",497,6,43,40,new Color(0,0,0,0));
            Bind(close,ClosePages);
            Label(close,"×",0,0,43,40,27,Color.white,TextAnchor.MiddleCenter);
            Box(panel,"Rule",23,51,508,1,Line);
            Label(panel,"ЛОКАЛЬНЕ СХОВИЩЕ",24,60,495,28,15,Color.white);
            var location = Panel(panel,"MediaFolder",24,91,506,41,Glass,Line);
            Icon(location,3,14,10,21,Color.white);
            Label(location,MediaRoot,47,0,358,41,14,Color.white);
            storageSummary = Label(location,"…",399,0,94,41,14,Muted,TextAnchor.MiddleRight);
            Box(panel,"Rule",23,146,508,1,Line);
            modelDropdown = BuildModelDropdown(panel);
            Label(panel,"ФОРМАТ ДАНИХ",24,189,504,25,15,Color.white);
            formatLabels[0] = MediaButton(panel,"Photo","Фото (JPG + YOLO .txt)",24,216,249,41,0,()=>SetFormat(0));
            formatLabels[1] = MediaButton(panel,"Video","Відео (MP4 + трекінг .txt)",281,216,249,41,0,()=>SetFormat(1));
            foreach (var text in formatLabels) { text.fontSize = 15; text.resizeTextForBestFit = true; text.resizeTextMinSize = 11; text.resizeTextMaxSize = 15; }
            Box(panel,"Rule",23,265,508,1,Line);
            Label(panel,"ОБСЯГ",24,269,196,33,15,Color.white);
            unit = Label(panel,"",300,269,230,33,14,Muted,TextAnchor.MiddleRight);
            for (int i=0;i<4;i++)
            {
                int choice=i;
                sizeLabels[i] = MediaButton(panel,"Amount"+i,"",24+i*129,304,119,39,0,() =>
                {
                    volumeChoice[format] = choice;
                    SetFormat(format);
                });
            }
            SetFormat(0);
            var preview = MediaButton(panel,"StartGeneration","СТАРТ ГЕНЕРАЦІЇ",24,360,249,46,0,BeginDataset);
            Highlight(preview.transform.parent.GetComponent<LandscapeGlass>(),true);
            var clear = MediaButton(panel,"Clear","ОЧИСТИТИ ДАТАСЕТ",281,360,249,46,13,RequestClear);
            clear.color = Red;
            var face = clear.transform.parent.GetComponent<LandscapeGlass>();
            face.Style(Red,9);
            face.color = new Color32(54,21,28,234);
            face.GetComponentInChildren<LandscapeGlyph>(true).color = Red;
            RefreshModelChoices();
            panel.gameObject.SetActive(false);
            return panel;
        }

        public void Build(UnityAction rebuild, UnityAction seasonChange, UnityAction weatherChange, UnityAction viewChange,
            UnityAction<int> setQuality, Camera camera)
        {
            if (screen) return;
            view = camera;
            var previousLayout = transform.Find("Landscape UI");
            if (previousLayout)
            {
                previousLayout.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(previousLayout.gameObject);
                else DestroyImmediate(previousLayout.gameObject);
            }
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            screen = Box(transform,"Landscape UI",0,0,0,0);
            ComponentFor<LandscapeViewport>(screen.gameObject).Apply();
            BuildHeader();
            BuildFooter();
            menu = Box(screen,"Navigation",43,116,394,500);
            Label(menu,"ГОЛОВНЕ МЕНЮ",0,0,143,24,16,Color.white);
            Label(menu,"//     MAIN NAVIGATION",148,0,200,24,14,Muted);

            var models = Page("TrainingPanel","НАВЧАННЯ");
            Label(models,"Збережені файли моделей",18,64,329,30,16,Color.white);
            modelSummary = Label(models,"",18,100,329,30,16,Accent);
            modelFiles = Label(models,"",18,140,329,150,15,Muted);
            var practice = Page("PracticePanel","ПРАКТИКА");
            Label(practice,"Огляд ландшафту\nПКМ — огляд камерою\nESC — повернути меню",18,60,329,106,16,Muted);
            Action(practice,"PracticeView","Змінити ракурс",18,183,329,viewChange);
            Action(practice,"Preview","Чистий перегляд",18,244,329,TogglePreview);
            var storage = BuildStorage();
            var hangar = Page("HangarPanel","АНГАР");
            Label(hangar,"Об’єкти ландшафту",18,65,329,32,17,Color.white);
            treeSummary = Label(hangar,"",18,108,329,98,15,Muted);
            Action(hangar,"ObjectView","Змінити ракурс",18,245,329,viewChange);
            var world = Page("EnvironmentPanel","СЕРЕДОВИЩЕ");
            season = Action(world,"Season","Сезон",18,70,329,seasonChange);
            weather = Action(world,"Weather","Погода",18,124,329,weatherChange);
            viewpoint = Action(world,"View","Ракурс",18,178,329,viewChange);
            Action(world,"Rebuild","Нова локація",18,253,329,rebuild);
            var settings = Page("SettingsPanel","НАЛАШТУВАННЯ");
            BuildSettings(settings,setQuality);
            analytics = BuildAnalytics();
            BuildWidgets();
            Tab("SimulationTab","Симуляція",ClosePages);
            Tab("AnalyticsTab","Аналітика",()=>Open(analytics,1));
            Tab("DatasetsTab","Датасети",()=>Open(storage,2));
            Row("Training","НАВЧАННЯ","TRAIN","Збережені файли моделей",Amber,()=>Open(models));
            Row("Practice","ПРАКТИКА","PRACTICE","Огляд ландшафту",Accent,()=>Open(practice));
            Row("Datasets","ДАТАСЕТИ","DATASETS","Фото, відео та сховище",Muted,()=>Open(storage,2));
            Row("Hangar","АНГАР","HANGAR","Об’єкти ландшафту",Muted,()=>Open(hangar));
            Row("Environment","СЕРЕДОВИЩЕ","ENVIRONMENT","Локації, погода та умови",Muted,()=>Open(world));
            Row("Settings","НАЛАШТУВАННЯ","SETTINGS","Система, графіка, керування",Muted,()=>Open(settings));
            Row("Quit","ВИХІД","EXIT","Завершити симуляцію",Red,()=>Ask("Завершити сеанс?","Перегляд ландшафту буде закрито.",Quit));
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
            if (!screen || !dialog || (datasetRunner && datasetRunner.IsRunning)) return;
            if (previewing && Input.GetKeyDown(KeyCode.Escape)) { TogglePreview(); return; }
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
            if (Input.GetMouseButton(1) && EventSystem.current && !dialog.gameObject.activeSelf && !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
                view.transform.Rotate(-Input.GetAxis("Mouse Y")*look,Input.GetAxis("Mouse X")*look,0,Space.Self);
            elapsed += Time.unscaledDeltaTime;
            frames++;
            if (elapsed < .9f) return;
            stats.text = $"{frames/elapsed:0.0} FPS    /    {elapsed*1000/frames:0.0} ms";
            UpdateDashboard();
            elapsed = 0;
            frames = 0;
        }

        public void SetForestAvailable(bool available)
        {
            hasForest = available;
            if (!available) qualityText.text = "Unity Terrain";
        }

        public void SetBusy(bool value)
        {
            busy = value;
            elapsed = 0;
            frames = 0;
            foreach (var b in controls) b.interactable = !value && (b != qualityButton || hasForest);
            if (busy) status.text = "Створення ландшафту…";
            status.gameObject.SetActive(busy || failed || counts);
            if (!busy && !currentPage && !dialog.gameObject.activeSelf) Focus(rows[0]);
        }

        public void ShowWorld(string seasonName, string sky, string viewName, TerrainData data)
        {
            failed = false;
            season.text = "Сезон   /   "+seasonName;
            weather.text = "Погода   /   "+sky;
            viewpoint.text = "Камера   /   "+viewName;
            status.text = $"Дерев  {data.treeInstanceCount:N0}";
            treeSummary.text = $"{data.size.x:0} × {data.size.z:0} м\n{status.text}\nВидів  {data.treePrototypes.Length}";
            var position = view.transform.position;
            telemetry.text = $"X {position.x:0}   Z {position.z:0}   ALT {position.y:0.0} м    /    {seasonName} · {sky}";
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

        private void CloseDialog() { confirmed = null; dialog.gameObject.SetActive(false); Focus(beforeDialog); }

        private void ResetFolders()
        {
            if (busy || (datasetRunner && datasetRunner.IsRunning)) return;
            refreshRequested = true;
            try { Ask("Сховище", FolderReset.ArchiveMedia(MediaRoot), null); }
            catch (Exception error) { Ask("Помилка сховища",error.Message,null); Debug.LogWarning(error.Message,this); }
            RequestScan();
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
