using System.Collections.Generic;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.Rendering;

namespace CubeShift.LevelDesign
{
    /// <summary>One transparent renderer beneath the playing cube. Print fragments are clipped
    /// to up to nine actual supported panels, never drawn on empty space or over a closed bridge.
    /// Keeps the landing readable even with real-time shadows off. No raycasts or recurring allocations.</summary>
    [DisallowMultipleComponent]
    public sealed class CampaignContactShade : MonoBehaviour
    {
        private const int Maximum=9;
        private Mesh mesh;
        private MeshRenderer ink;
        private readonly Vector3[] vertices=new Vector3[Maximum*4],uv=new Vector3[Maximum*4];
        private readonly Dictionary<Vector2Int,TileBase> cells=new();
        private PlayerCubeController player;
        private float step;
        private Vector3 origin;
        private int lastPieces;
        public int VisibleFragments {get;private set;}

        public static void Bind(Transform parent,PlayerCubeController actor,IReadOnlyList<TileBase> tiles,float spacing,Vector3 gridOrigin)
        {
            if(!Application.isPlaying||actor==null||tiles==null||tiles.Count==0)return;
            var mat=Resources.Load<Material>("CubeShift/FloorContact");
            if(mat==null||mat.shader==null||!mat.shader.isSupported)return; // pure decoration: never block a playable board
            var root=new GameObject("Cube contact / clipped to floor",typeof(MeshFilter),typeof(MeshRenderer));
            root.transform.SetParent(parent,false);
            var shade=root.AddComponent<CampaignContactShade>();shade.player=actor;shade.step=spacing;shade.origin=gridOrigin;
            for(int i=0;i<tiles.Count;i++)
            {
                var t=tiles[i];if(t==null)continue;
                if(!shade.cells.TryGetValue(t.GridPosition,out var prev)||prev.transform.position.y<t.transform.position.y)shade.cells[t.GridPosition]=t;
            }
            shade.mesh=new Mesh{name="Atlas / contact pool",hideFlags=HideFlags.DontSave};shade.mesh.MarkDynamic();
            shade.mesh.vertices=shade.vertices;
            var indices=new int[Maximum*6];
            for(int i=0;i<Maximum;++i)
            {
                int v=i*4,k=i*6;
                indices[k]=v;indices[k+1]=v+2;indices[k+2]=v+1;indices[k+3]=v;indices[k+4]=v+3;indices[k+5]=v+2;
            }
            shade.mesh.triangles=indices;
            root.GetComponent<MeshFilter>().sharedMesh=shade.mesh;
            shade.ink=root.GetComponent<MeshRenderer>();shade.ink.sharedMaterial=mat;shade.ink.enabled=false;
            shade.ink.shadowCastingMode=ShadowCastingMode.Off;shade.ink.receiveShadows=false;
            shade.ink.lightProbeUsage=LightProbeUsage.Off;shade.ink.reflectionProbeUsage=ReflectionProbeUsage.Off;
            shade.Refresh();
        }

        private void LateUpdate()=>Refresh();
        private void Refresh()
        {
            if(player==null||ink==null||player.IsFalling||!player.isActiveAndEnabled||step<=0f)
            {VisibleFragments=0;if(ink!=null)ink.enabled=false;return;}
            Vector3 p=player.transform.position;
            int ax=Mathf.RoundToInt((p.x-origin.x)/step),az=Mathf.RoundToInt((p.z-origin.z)/step),used=0;
            bool changed=false; Bounds bounds=default;bool found=false;
            for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)
            {
                if(!cells.TryGetValue(new(ax+x,az+z),out var tile)||tile==null||!tile.gameObject.activeInHierarchy||
                    !tile.ProvidesFloor||!tile.CanEnter(player))continue;
                Vector3 center=tile.transform.position,size=tile.transform.lossyScale;
                if(!FloorContactPatch.Clip(p.x,p.y,p.z,player.CubeSize,step,center.x,center.y+.1f,center.z,
                    Mathf.Abs(size.x),Mathf.Abs(size.z),out var patch))continue;
                int start=used++*4;
                Add(start,patch.Left,patch.Near,patch,ref changed,ref bounds,ref found);
                Add(start+1,patch.Right,patch.Near,patch,ref changed,ref bounds,ref found);
                Add(start+2,patch.Right,patch.Far,patch,ref changed,ref bounds,ref found);
                Add(start+3,patch.Left,patch.Far,patch,ref changed,ref bounds,ref found);
            }
            VisibleFragments=used;
            ink.enabled=found;
            if(!found)return;
            for(int i=used*4;i<lastPieces*4;i++){vertices[i]=vertices[0];uv[i]=Vector3.zero;}
            if(changed||used!=lastPieces)
            {
                mesh.SetVertices(vertices);mesh.SetUVs(0,uv);bounds.Expand(.02f);mesh.bounds=bounds;
            }
            lastPieces=used;
        }
        private void Add(int i,float x,float z,FloorContactPatch p,ref bool changed,ref Bounds bounds,ref bool found)
        {
            Vector3 v=transform.InverseTransformPoint(new Vector3(x,p.Height,z));
            Vector3 t=new Vector3((x-p.Cx)*p.ReciprocalRadius,(z-p.Cz)*p.ReciprocalRadius,p.Opacity);
            if(!vertices[i].Equals(v)||!uv[i].Equals(t)){vertices[i]=v;uv[i]=t;changed=true;}
            if(!found){bounds=new Bounds(v,Vector3.zero);found=true;}else bounds.Encapsulate(v);
        }
        private void OnDestroy(){if(mesh!=null)Destroy(mesh);}
    }
}
