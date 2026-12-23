using CubeShift.LevelDesign;
using UnityEngine;

namespace CubeShift.Core
{
    /// <summary>Only player-earned bests for the very same puzzle. Never consults the
    /// developer's solution, pre-populates a route, contacts a server, or deletes saves on read.</summary>
    public static class PersonalRouteNotebook
    {
        public static bool TryRead(LevelData data,out PersonalRouteRecord route)
        {
            route=null;
            if(data==null||data.Tiles==null)return false;
            int stage=CampaignRules.SceneNumber(data.LevelName);
            if(!CampaignRules.IsLevel(stage)||!ProgressManager.IsCompleted(stage))return false;
            int best=ProgressManager.GetBestMoves(stage);
            if(best<=0||best>PersonalRouteTape.MaxTurns)return false;
            string saved=CampaignPreferences.GetString(PersonalRouteTape.Prefix+stage,"");
            if(string.IsNullOrEmpty(saved))return false;
            return ReadValid(saved,data,best,LayoutTag(data),out route);
        }

        // Called after a settled goal, and only after the ordinary scoring owner has already
        // saved this finish. Worse runs never replace the player's best course. A tie can fill
        // a missing/stale record, but never replaces a different valid route with equal moves.
        public static bool TryKeep(LevelData data,int stage,int moves,PersonalRouteTape trace)
        {
            if(data==null||data.Tiles==null||trace==null||!CampaignRules.IsLevel(stage)||
               CampaignRules.SceneNumber(data.LevelName)!=stage||!ProgressManager.IsCompleted(stage)||
               moves<=0||moves!=ProgressManager.GetBestMoves(stage)||moves!=trace.Count||
               moves>PersonalRouteTape.MaxTurns)return false;
            string key=PersonalRouteTape.Prefix+stage;
            ulong tag=LayoutTag(data);
            string prior=CampaignPreferences.GetString(key,"");
            if(!string.IsNullOrEmpty(prior)&&ReadValid(prior,data,moves,tag,out _))return false;
            if(!trace.TryEncode(tag,out var text)||!ReadValid(text,data,moves,tag,out _))return false;
            CampaignPreferences.SetString(key,text);CampaignPreferences.Save();
            return true;
        }

        private static bool ReadValid(string text,LevelData data,int moves,ulong tag,out PersonalRouteRecord record)
        {
            record=null;
            if(moves<data.ParMoves||!PersonalRouteRecord.TryDecode(text,tag,moves,
                data.StartPosition.x,data.StartPosition.y,out var path))return false;
            // The format describes settled positions, which must be on an authored floor.
            // Forced intermediate overflights may legally include voids, so don't reject those.
            var squares=new System.Collections.Generic.Dictionary<Vector2Int,LevelTileType>(data.Tiles.Count);
            foreach(var e in data.Tiles)if(e!=null && e.TileType!=LevelTileType.Empty)squares[e.Coordinate]=e.TileType;
            for(int i=0;i<=path.Count;i++)
            {
                if(!squares.TryGetValue(new Vector2Int(path.GetX(i),path.GetZ(i)),out var kind))return false;
                if(i==0 && kind!=LevelTileType.Start || i==path.Count && kind!=LevelTileType.Goal)return false;
            }
            record=path;return true;
        }

        public static ulong LayoutTag(LevelData data)
        {
            // FNV is a compact compatibility tag, not a security protection. It is computed
            // from published mechanical fields only (never translated text or a hint/solution).
            unchecked {
                ulong h=14695981039346656037UL;
                void Byte(int n){h=(h^(byte)n)*1099511628211UL;}
                void Int(int n){Byte(n);Byte(n>>8);Byte(n>>16);Byte(n>>24);}
                void Text(string s){s??="";Int(s.Length);foreach(char c in s){Byte(c);Byte(c>>8);}}
                if(data==null||data.Tiles==null)return 0;
                Int(1);Text(data.LevelName);Int(data.Width);Int(data.Height);Int(data.StartPosition.x);Int(data.StartPosition.y);
                Int((int)data.RequiredObjectives);Int(data.ParMoves);Int(data.Tiles.Count);
                foreach(var e in data.Tiles)
                {
                    if(e==null){Int(-1);continue;}
                    Int(e.Coordinate.x);Int(e.Coordinate.y);Int((int)e.TileType);Int(e.HeightLevel);
                    Text(e.LinkId);Int((int)e.RequiredFace);Int((int)e.PlateActivationMode);Byte(e.StartsActive?1:0);Byte(e.SingleUse?1:0);
                }
                return h;
            }
        }
    }
}
