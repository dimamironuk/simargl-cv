using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Simargl.World
{
    public sealed partial class LandscapeHud
    {
        private RectTransform capturePanel, previewImage, outline, previewTag;
        private TextMeshProUGUI progressLabel, tagLabel;
        [SerializeField] private bool drawLiveBoxesOnGUI=true;
        private void OnGUI()
        {
            if(!drawLiveBoxesOnGUI || Event.current.type!=EventType.Repaint || batch==null || !previewImage || batch.Studio.Box.width<=0)return;
            var corners=new Vector3[4];previewImage.GetWorldCorners(corners);
            var a=RectTransformUtility.WorldToScreenPoint(null,corners[1]);var b=RectTransformUtility.WorldToScreenPoint(null,corners[3]);
            var bounds=batch.Studio.Box;
            float x=Mathf.Lerp(a.x,b.x,bounds.xMin), y=Screen.height-Mathf.Lerp(a.y,b.y,bounds.yMin);
            float w=(b.x-a.x)*bounds.width,h=(a.y-b.y)*bounds.height;
            var old=GUI.color;GUI.color=Amber;
            GUI.DrawTexture(new Rect(x,y,w,2),Texture2D.whiteTexture);GUI.DrawTexture(new Rect(x,y+h-2,w,2),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x,y,2,h),Texture2D.whiteTexture);GUI.DrawTexture(new Rect(x+w-2,y,2,h),Texture2D.whiteTexture);GUI.color=old;
        }

        private void OpenCaptureOverlay()
        {
            capturePanel = Box(transform,"Photo preview",0,0,0,0,Color.black);
            capturePanel.anchorMin = Vector2.zero;
            capturePanel.anchorMax = Vector2.one;
            previewImage = Box(capturePanel,"Image",0,0,0,0);
            var image = previewImage.gameObject.AddComponent<RawImage>();
            image.texture = batch.Studio.Image;
            image.raycastTarget = false;
            outline = Box(previewImage,"Frame",0,0,0,0);
            foreach (bool horizontal in new[]{true,false})
            foreach (float edge in new[]{0f,1f})
            {
                var side = Box(outline,"Line",0,0,horizontal ? 0 : 2,horizontal ? 2 : 0,Amber);
                side.anchorMin = horizontal ? new Vector2(0,edge) : new Vector2(edge,0);
                side.anchorMax = horizontal ? new Vector2(1,edge) : new Vector2(edge,1);
                side.pivot = side.anchorMin;
            }
            previewTag = Box(previewImage,"Tag",0,0,178,26,Ink);
            tagLabel = Label(previewTag,"",4,0,170,26,13,Color.white,TextAlignmentOptions.Center,monoRegular);
            var strip = Box(capturePanel,"Stop",0,0,0,36,Ink);
            strip.anchorMin = strip.pivot = Vector2.zero;
            strip.anchorMax = Vector2.right;
            var stop = strip.gameObject.AddComponent<Button>();
            stop.targetGraphic = strip.GetComponent<Image>();
            stop.onClick.AddListener(()=>stopRequested=true);
            progressLabel = Label(strip,"",0,0,0,36,14,Color.white,TextAlignmentOptions.Center,monoMedium);
            progressLabel.rectTransform.anchorMax = Vector2.one;
            outline.gameObject.SetActive(false);
            previewTag.gameObject.SetActive(false);
        }

        private void RefreshCaptureOverlay()
        {
            var studio = batch.Studio;
            Vector2 canvas = capturePanel.rect.size;
            var dims = new Vector2(studio.Image.width,studio.Image.height);
            dims *= Mathf.Min(canvas.x/dims.x,canvas.y/dims.y);
            previewImage.sizeDelta = dims;
            previewImage.anchoredPosition = Vector2.Scale(canvas-dims,new Vector2(.5f,-.5f));
            var bounds = studio.Box;
            if (bounds.width <= 0) return;
            outline.gameObject.SetActive(true);
            previewTag.gameObject.SetActive(true);
            outline.anchoredPosition = new Vector2(bounds.x*dims.x-3,-bounds.y*dims.y+3);
            outline.sizeDelta = Vector2.Scale(bounds.size,dims)+Vector2.one*6;
            previewTag.anchoredPosition = new Vector2(Mathf.Min(outline.anchoredPosition.x,dims.x-178),
                Mathf.Min(0,outline.anchoredPosition.y+26));
            tagLabel.text = $"{studio.Entry.LabelName}   {studio.Distance:0.0} {(english ? "m" : "м")}";
            progressLabel.text = english ? $"Progress {batch.Progress}    |    [ESC] Stop" : $"Прогрес {batch.Progress}    |    [ESC] Зупинити";
        }
    }
}
