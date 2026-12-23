using System;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>Reads an immutable best-finish record, drawing the authored layout plus two settled cells.
    /// No live player, board object, input command or solver is accessed by this page.</summary>
    internal sealed class PersonalRoutePage
    {
        private readonly LevelData data;
        private readonly PersonalRouteRecord route;
        private readonly int chapter;
        private readonly Action leave;
        private readonly Action<int> changed;
        private readonly TMP_Text count,action,face,cell;
        private readonly AtlasDiagram map;
        private readonly Button start,previous,next,last,back;
        private int step;

        public PersonalRoutePage(RectTransform frame,LevelData data,PersonalRouteRecord record,int boundary,int chapter,
            bool compact,float width,float height,Color accent,Action<int> changed,Action leave)
        {
            this.data=data;route=record;this.chapter=chapter;this.changed=changed;this.leave=leave;
            float top=height*.5f,body=compact?width-44:324;
            float mapX=compact?0:-180,mapY=compact?62:4,mapWidth=compact?width-44:342,mapHeight=compact?168:184;
            float infoX=compact?0:180;
            InterfaceKit.Label(frame,"Saved route heading",AtlasText.T("My best route","En iyi rotam"),0,top-72,width-44,43,32,CampaignTheme.Paper,true,TextAlignmentOptions.Left,23);
            InterfaceKit.Label(frame,"Saved route explanation",AtlasText.T("Your recorded finish • Authored layout, not the live board","Kayıtlı bitirişin • Canlı tahta değil, başlangıç planı"),0,top-108,width-44,24,13,accent,
                false,TextAlignmentOptions.Left,11);
            InterfaceKit.Box(frame,"Saved route drawing well",mapX,mapY,mapWidth,mapHeight,CampaignTheme.Night);
            map=AtlasDiagram.Create(frame,AtlasDiagram.View.Route,mapX,mapY,mapWidth-18,mapHeight-12,chapter,data);
            InterfaceKit.Label(frame,"Saved route legend",AtlasText.T("Outlined: previous cell  /  Filled: selected cell\nDotted: links settled cells; no live barriers shown",
                "Çerçeve: önceki karo  /  Dolu: seçili karo\nNoktalı: durulan karolar; canlı engeller gösterilmez"),mapX,compact?-42:-112,mapWidth,compact?35:40,12,CampaignTheme.Secondary,false,
                TextAlignmentOptions.Center,10.5f);
            count=InterfaceKit.Label(frame,"Saved move","",infoX,compact?-83:69,body,compact?34:41,compact?22:30,CampaignTheme.Paper,true,TextAlignmentOptions.Left,17);
            action=InterfaceKit.Label(frame,"Saved direction and distance","",infoX,compact?-115:17,body,compact?28:42,compact?15:19,accent,true,TextAlignmentOptions.Left,12);
            face=InterfaceKit.Label(frame,"Saved bottom face","",infoX,compact?-143:-31,body,compact?23:36,compact?15:19,CampaignTheme.Paper,false,TextAlignmentOptions.Left,12);
            cell=InterfaceKit.Label(frame,"Saved cell","",infoX,compact?-165:-59,body,compact?20:22,12,CampaignTheme.Secondary,false,TextAlignmentOptions.Left,11);
            float buttonWidth=(body-18)/4f, pitch=buttonWidth+6, y=compact?-196:-111;
            start=InterfaceKit.Button(frame,"Saved first",AtlasText.T("First","İlk"),infoX-pitch*1.5f,y,buttonWidth,42,()=>Select(0),accent);
            previous=InterfaceKit.Button(frame,"Saved previous",AtlasText.T("< Prev","< Önce"),infoX-pitch*.5f,y,buttonWidth,42,()=>Select(step-1),accent);
            next=InterfaceKit.Button(frame,"Saved next",AtlasText.T("Next >","Sonra >"),infoX+pitch*.5f,y,buttonWidth,42,()=>Select(step+1),accent);
            last=InterfaceKit.Button(frame,"Saved last",AtlasText.T("Last","Son"),infoX+pitch*1.5f,y,buttonWidth,42,()=>Select(route.Count),accent);
            back=InterfaceKit.Button(frame,"Back from saved route",AtlasText.T("Back to guide","Rehbere dön"),0,-top+33,compact?width-44:340,44,()=>this.leave?.Invoke(),accent,true,true);
            step=Mathf.Clamp(boundary,0,route.Count);Refresh();
        }

        public Selectable Preferred=>next.interactable?next:previous.interactable?previous:back;
        private Vector2Int Position(int i)=>new Vector2Int(route.GetX(i),route.GetZ(i));
        private void Select(int boundary)
        {
            int selected=Mathf.Clamp(boundary,0,route.Count);
            if(step==selected)return;
            step=selected;changed?.Invoke(step);Refresh();
            if(EventSystem.current!=null && EventSystem.current.currentSelectedGameObject is GameObject focused &&
                focused.TryGetComponent(out Button b) && !b.IsInteractable())InterfaceKit.Focus(Preferred);
        }
        private void Refresh()
        {
            Vector2Int position=Position(step);
            map.SetSavedBoundaries(chapter,data,position,step>0?Position(step-1):(Vector2Int?)null);
            count.text=AtlasText.T("Move "+step+" / "+route.Count,"Hamle "+step+" / "+route.Count)+(step==route.Count?AtlasText.T(" • Finish"," • Bitiş"):string.Empty);
            if(step==0)action.text=AtlasText.T("Start • no move yet","Başlangıç • henüz hamle yok");
            else
            {
                string direction=Direction(route.GetDirection(step));
                int span=route.GetDistance(step);
                action.text=direction+"   /   "+AtlasText.T(span==1?"1 cell":span+" cells",span+" karo");
            }
            face.text=AtlasText.T("Bottom face: ","Alt yüz: ")+RouteNotation.Face((CubeFace)route.GetBottom(step));
            string previousCell=step>0?AtlasText.T("Previous ","Önceki ")+"("+route.GetX(step-1)+", "+route.GetZ(step-1)+")   /   ":string.Empty;
            cell.text=previousCell+AtlasText.T("Cell ","Karo ")+"("+position.x+", "+position.y+")";
            start.interactable=previous.interactable=step>0;
            next.interactable=last.interactable=step<route.Count;
        }

        private static string Direction(char code) => code switch
        {
            'U'=>AtlasText.T("Up ↑","Yukarı ↑"),
            'D'=>AtlasText.T("Down ↓","Aşağı ↓"),
            'L'=>AtlasText.T("Left ←","Sol ←"),
            'R'=>AtlasText.T("Right →","Sağ →"),
            _=>AtlasText.T("Recorded move","Kayıtlı hamle")
        };
    }
}
