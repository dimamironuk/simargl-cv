using Text = TMPro.TextMeshProUGUI;
using TMPro;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Simargl.World
{
    public sealed partial class LandscapeHud
    {
        private const string Prefix = "Simargl.UI.";
        private readonly List<Action> refreshSettings = new List<Action>();
        private bool english, coordinates, counts, showHud;
        private int look, volume, resolution, fullscreen;
        private Text[] labels;
        private readonly Dictionary<Text,string> original = new Dictionary<Text,string>();
        private readonly Dictionary<Text,string> displayed = new Dictionary<Text,string>();
        private readonly Vector2Int[] sizes = {new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(640,640)};
        private static int Read(string key,int fallback,int max) =>
            Mathf.Clamp(PlayerPrefs.GetInt(Prefix+key,fallback),0,max);

        private void BuildSettings(RectTransform panel,UnityAction<int> qualityChanged)
        {
            panel.sizeDelta = new Vector2(440,372);
            int slot=0;
            Text Option(string key,string ua,string en,string[] values,int initial,Action<int> apply)
            {
                int index = Read(key,initial,values.Length-1);
                apply(index);
                Text label=null;
                label=Action(panel,key,"",12+slot%2*210,66+slot/2*58,201,() =>
                {
                    index=(index+1)%values.Length;
                    PlayerPrefs.SetInt(Prefix+key,index);
                    PlayerPrefs.Save();
                    apply(index);
                    ApplyPreferences();
                });
                refreshSettings.Add(()=>label.text=(english?en:ua)+"\n"+values[index]);
                slot++;
                return label;
            }
            var toggle=new[]{"Вимк.","Увімк."};
            Option("Language","Мова","Language",new[]{"Українська","English"},0,i=>english=i==1);
            qualityText=Option("Detail","Якість","Quality",Modes,0,i=>{quality=i;qualityChanged?.Invoke(i);});
            qualityButton=qualityText.transform.parent.GetComponent<Button>();
            Option("Resolution","Роздільність","Resolution",new[]{"1280×720","1920×1080","640×640"},0,i=>{resolution=i;ApplyScreen();});
            Option("Fullscreen","Екран","Display",new[]{"Віконний","Повноекранний"},Screen.fullScreen?1:0,i=>{fullscreen=i;ApplyScreen();});
            Option("Meter","FPS / ms","FPS / ms",toggle,1,i=>showStats=i==1);
            Option("Position","Координати","Coordinates",toggle,1,i=>coordinates=i==1);
            Option("Count","Кількість дерев","Tree count",toggle,1,i=>counts=i==1);
            Option("Volume","Гучність","Volume",new[]{"0%","25%","50%","75%","100%"},4,i=>{volume=i;if(Application.isPlaying)AudioListener.volume=volume*.25f;});
            Option("HUD","Інтерфейс огляду","Preview HUD",toggle,1,i=>showHud=i==1);
            Option("Look","Огляд (ПКМ)","Look (RMB)",new[]{"1×","2×","3×","4×"},1,i=>look=i+1);
        }
        private void AddFolderShortcut(RectTransform storage)
        {
            var shortcut = Panel(storage,"OpenMediaFolder",356,57,174,30,Glass,Accent);
            Bind(shortcut,OpenMediaFolder);
            Label(shortcut,"ВІДКРИТИ ПАПКУ",0,0,174,30,13,Accent,TextAlignmentOptions.Center);
        }

        private void OpenMediaFolder()
        {
            try
            {
                var path = FolderReset.PrepareMedia(MediaRoot).FullName;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                    Verb = "open"
                })) { }
#else
                Application.OpenURL(new Uri(path).AbsoluteUri);
#endif
            }
            catch (Exception error)
            {
                Ask("Сховище недоступне",error.Message,null);
            }
        }

        private void ApplyScreen()
        {
            if (!Application.isPlaying || Application.isEditor ||
                !(PlayerPrefs.HasKey(Prefix+"Resolution")||PlayerPrefs.HasKey(Prefix+"Fullscreen"))) return;
            var size=sizes[resolution];
            Screen.SetResolution(size.x,size.y,fullscreen==1?FullScreenMode.FullScreenWindow:FullScreenMode.Windowed);
        }
        private void ApplyPreferences()
        {
            foreach(var refresh in refreshSettings)refresh();
            foreach (var row in rowLabels) row.suffix.gameObject.SetActive(!english);
            stats.gameObject.SetActive(showStats);
            telemetry.gameObject.SetActive(coordinates);
            status.gameObject.SetActive(counts || busy || failed);
            if(labels==null)labels=screen.GetComponentsInChildren<Text>(true);
            Localize();
        }
        private static readonly string[,] Terms = {
            {"ВІДКРИТИ ПАПКУ","OPEN FOLDER"},{"ПЕРЕВІРИТИ","CHECK"},
            {"Генерацію завершено","Generation complete"},{"Помилка запису","Write error"},
            {"Завершується читання файлів. Закрийте вікно, щоб скасувати очищення.","Waiting for file reads to finish. Close this window to cancel."},
            {"СТАРТ ГЕНЕРАЦІЇ","START GENERATION"},{"Всі моделі (Мікс)","All models (Mix)"},{"Модель ","Model "},{"Фото (JPG + YOLO .txt)","Photo (JPG + YOLO .txt)"},{"Відео (MP4 + трекінг .txt)","Video (MP4 + tracking .txt)"},
            {"На диску","Disk usage"},{"РОЗПОДІЛ ОБСЯГУ","STORAGE BREAKDOWN"},{"Інші файли","Other files"},
            {"Оновити","Refresh"},{"Оновлення…","Refreshing…"},{"Оновлено","Updated"},{"Сховище недоступне","Storage unavailable"},
            {"Порожніх файлів","Empty files"},{"Сховище порожнє","Storage empty"},{"Чистий перегляд","Clean preview"},
            {"Вибір обсягу не запускає запис","Size selection does not start recording"},
            {"ЛОКАЛЬНЕ СХОВИЩЕ","LOCAL STORAGE"},{"ФОРМАТ ДАНИХ","MEDIA FORMAT"},{"Фото, відео та сховище","Photos, videos and storage"},
            {"Фото (JPG)","Photos (JPG)"},{"Відео (MP4)","Videos (MP4)"},{"Фото","Photos"},{"Відео","Videos"},{"ОБСЯГ","QUANTITY"},{"кадрів","frames"},{"роликів","clips"},
            {"ПЕРЕГЛЯД СЦЕНИ","PREVIEW SCENE"},{"ОЧИСТИТИ ДАТАСЕТ","CLEAR DATASET"},
            {"Усі файли та підпапки в Photos і Videos буде видалено безповоротно.","Permanently delete all files and subfolders in Photos and Videos."},
            {"ГОЛОВНЕ МЕНЮ","MAIN MENU"},{"Симуляція","Simulation"},{"АНАЛІТИКА","ANALYTICS"},{"Аналітика","Analytics"},
            {"Датасети","Datasets"},{"РЕСУРСИ","RESOURCES"},{"СИСТЕМА","SYSTEM"},{"Моделі","Models"},{"Пресети погоди","Weather presets"},
            {"Двигун","Engine"},{"Графіка","Graphics"},{"Дані","Data"},{"Вибрати","Select"},{"Назад","Back"},
            {"Кількість кадрів","Frame count"},{"Лише вибір розміру.","Size selection only."},{"Видів","Species"},
            {"Збережені файли моделей","Saved model files"},{"Огляд ландшафту","Landscape preview"},
            {"Денна панорама","Daylight panorama"},{"денна панорама","daylight panorama"},
            {"Змінити ракурс","Change view"},{"ПКМ — огляд камерою","RMB — look around"},{"повернути меню","show menu"},
            {"Керування сховищем","Local storage"},{"Об’єкти ландшафту","Landscape objects"},{"Локації, погода та умови","Maps, weather and seasons"},
            {"Система, графіка, керування","System, graphics and controls"},{"Завершити симуляцію","Exit simulation"},{"Продуктивність сцени","Scene performance"},
            {"НАВЧАННЯ","TRAINING"},{"ПРАКТИКА","PRACTICE"},{"ДАТАСЕТИ","DATASETS"},{"АНГАР","HANGAR"},{"СЕРЕДОВИЩЕ","ENVIRONMENT"},{"НАЛАШТУВАННЯ","SETTINGS"},{"ВИХІД","QUIT"},
            {"Керування локальними файлами","Local file management"},{"Запис вимкнено","Recording off"},{"Очищення…","Clearing…"},{"Очистити обидві папки?","Clear both folders?"},{"Старі папки datasets і prepared_datasets перемістяться в ","Existing datasets and prepared_datasets will move to "},{"На їхньому місці з’являться порожні папки. Спершу зупиніть зовнішній запис.","Empty folders will replace them. Stop external recording first."},{"Очистити датасет","Clear dataset"},{"Завершити сеанс?","End session?"},{"Перегляд ландшафту буде закрито.","The landscape viewer will close."},{"Скасувати","Cancel"},{"Закрити","Close"},{"Так","Yes"},{"Сховище","Storage"},{"Обидві папки вже порожні.","Both folders are empty."},{"Попередні файли збережено в","Previous files saved to"},
            {"Сховати меню","Hide menu"},{"Меню","Menu"},{"Сезон","Season"},{"Погода","Weather"},{"Камера","Camera"},{"Нова локація","New location"},{"Весна","Spring"},{"Літо","Summer"},{"Осінь","Autumn"},{"Зима","Winter"},{"Ясно","Clear"},{"Хмарно","Cloudy"},{"Похмуро","Overcast"},{"Дощ","Rain"},{"Гроза","Storm"},{"Сніг","Snow"},{"Туман","Fog"},{"Захід","Sunset"},{"Панорама","Panorama"},{"Трава","Grass"},{"Каштан","Chestnut"},{"Дерев","Trees"},{"Створення ландшафту…","Generating terrain…"},{"Без запису","Recording off"},{"м (лок.)","m (local)"},{" м "," m "},{"Помилка","Error"},{"Вимк.","Off"},{"Увімк.","On"},{"Ультра","Ultra"},{"Еталон","Reference"},{"Швидкість","Performance"},{"Баланс","Balanced"},{"Повноекранний","Fullscreen"},{"Віконний","Windowed"},{"Ліс","Forest"}
        };
        private bool lastLanguage;
        private float nextLocalization;
        private void LateUpdate()
        {
            if (labels==null || !english && !lastLanguage || Time.unscaledTime<nextLocalization) return;
            nextLocalization=Time.unscaledTime+.25f;
            Localize();
        }
        private void Localize()
        {
            foreach(var label in labels)
            {
                bool changed=!displayed.TryGetValue(label,out var prior)||label.text!=prior;
                if(!changed && lastLanguage==english)continue;
                if(changed)original[label]=label.text;
                string value=original[label];
                if(english)for(int i=0;i<Terms.GetLength(0);i++)value=value.Replace(Terms[i,0],Terms[i,1]);
                label.text=value;
                displayed[label]=value;
            }
            lastLanguage=english;
        }
    }
}
