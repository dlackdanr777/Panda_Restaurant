using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using System;
using System.Diagnostics;
#endif

[DisallowMultipleComponent, DefaultExecutionOrder(115)]
public sealed class PandaTableLivePreview20 : MonoBehaviour
{
    const int PreviewLayer = 16;
    public PandaDetailLayout17 layout;
    public Camera captureCamera;
    public RawImage output;
    [Range(5,30)] public int framesPerSecond=15;

    sealed class RendererCopy
    {
        public SpriteRenderer source;
        public SpriteRenderer target;
        public int part;
    }

    readonly List<RendererCopy> copies=new();
    readonly HashSet<SpriteRenderer> sources=new();
    readonly List<SpriteRenderer> occupants=new();
    TableData table;
    TableFurnitureData candidate;
    TableFurniture furniture;
    Transform cloneRoot;
    Camera worldCamera;
    RenderTexture texture;
    float nextRender;
    bool dirty=true, rebuild=true;
    int renderedFrames;
#if UNITY_EDITOR
    double renderMilliseconds,lastRenderTime,intervalMinimum=double.PositiveInfinity,intervalMaximum;
    long allocatedBytes;
#endif

    public bool Active => texture && output && output.enabled && output.texture==texture;
    public int RenderedFrames => renderedFrames;
    public int RendererCount => copies.Count;
    public int RenderTextureCount => texture?1:0;
    public int Width => texture?texture.width:0;
    public int Height => texture?texture.height:0;
    public int EstimatedBytes => texture?texture.width*texture.height*4:0;
#if UNITY_EDITOR
    public double AverageRenderMilliseconds => renderedFrames>0?renderMilliseconds/renderedFrames:0;
    public double MinimumFrameInterval => double.IsPositiveInfinity(intervalMinimum)?0:intervalMinimum;
    public double MaximumFrameInterval => intervalMaximum;
    public long AllocatedBytes => allocatedBytes;
#endif

    void OnDisable()
    {
        Stop();
    }
    void OnDestroy()
    {
        Stop();
    }

    public bool TryRender(TableFurnitureData data)
    {
        if(!layout || !layout.furniture || !captureCamera || !output ||
            !layout.furniture.TryGetLivePreviewTable(data,out var targetTable) || !targetTable.TableFurniture)
        {
            Stop();
            return false;
        }
        if(table!=targetTable || candidate!=data || rebuild)
        {
            Prepare(targetTable,data);
            if(!Active) return false;
        }
        if(!output.rectTransform.gameObject.activeInHierarchy)return Active;
        float now=Time.unscaledTime;
        if(!dirty && (Time.timeScale==0 || now<nextRender))return Active;
        nextRender=now+1f/Mathf.Max(1,framesPerSecond);
        if(RefreshFrame())dirty=false;
        return Active;
    }

    public void Stop()
    {
        if(table)
        {
            table.OnChangeTableStateHandler-=InvalidateState;
            table.OnServiceChangedHandler-=InvalidateService;
        }
        table=null;candidate=null;furniture=null;worldCamera=null;
        if(output)
        {
            output.texture=null;
            output.enabled=false;
            output.raycastTarget=false;
        }
        if(captureCamera)
        {
            captureCamera.targetTexture=null;
            captureCamera.enabled=false;
        }
        ReleaseCopies();
        if(texture)
        {
            texture.Release();
            Destroy(texture);
            texture=null;
        }
        dirty=true;rebuild=true;nextRender=0;
    }

    void Prepare(TableData target,TableFurnitureData data)
    {
        if(table)
        {
            table.OnChangeTableStateHandler-=InvalidateState;
            table.OnServiceChangedHandler-=InvalidateService;
        }
        ReleaseCopies();
        table=target;candidate=data;furniture=table.TableFurniture;
        table.OnChangeTableStateHandler+=InvalidateState;
        table.OnServiceChangedHandler+=InvalidateService;
        cloneRoot=new GameObject("R205 Table Live Clones").transform;
        cloneRoot.gameObject.hideFlags=HideFlags.HideAndDontSave;
        for(int i=0;i<furniture.LivePreviewPartCount;++i)
        {
            var source=furniture.GetLivePreviewRenderer(i);
            if(!source)continue;
            AddCopy(source,i);
        }
        var party=table.CurrentParty;
        if(party!=null)
            foreach(var member in party.Members)
                if(member.Customer)
                    occupants.AddRange(member.Customer.GetComponentsInChildren<SpriteRenderer>(true));
        worldCamera=Camera.main;
        if(!worldCamera) {Stop();return;}
        ConfigureCamera();
        if(!EnsureTexture()) { Stop(); return; }
        output.texture=texture;
        output.color=Color.white;
        output.raycastTarget=false;
        output.enabled=true;
        dirty=true;rebuild=false;
    }

    void AddCopy(SpriteRenderer source,int part)
    {
        if(!source||!sources.Add(source))return;
        var go=new GameObject("copy "+source.name,typeof(SpriteRenderer));
        go.hideFlags=HideFlags.HideAndDontSave;
        go.layer=PreviewLayer;
        go.transform.SetParent(cloneRoot,false);
        var target=go.GetComponent<SpriteRenderer>();
        CopyRenderer(source,target);
        target.enabled=false;
        copies.Add(new RendererCopy{source=source,target=target,part=part});
    }

    static void CopyRenderer(SpriteRenderer source,SpriteRenderer target)
    {
        target.sprite=source.sprite;
        target.color=source.color;
        target.flipX=source.flipX;
        target.flipY=source.flipY;
        target.sortingLayerID=source.sortingLayerID;
        target.sortingOrder=source.sortingOrder;
        target.maskInteraction=source.maskInteraction;
        target.drawMode=source.drawMode;
        target.size=source.size;
        target.sharedMaterial=source.sharedMaterial;
    }

    bool RefreshFrame()
    {
        if(!texture||!furniture||!candidate||!captureCamera||!worldCamera)return false;
        Bounds frame=default;
        bool frameReady=false;
        foreach(var copy in copies)
        {
            if(!copy.source)
            {
                copy.target.enabled=false;
                continue;
            }
            CopyRenderer(copy.source,copy.target);
            if(copy.part>=0)
            {
                var sprite=furniture.GetLivePreviewSprite(candidate,copy.part);
                if(copy.source.gameObject.activeInHierarchy&&copy.source.enabled)
                    frame=Expand(frame,VisualWorldBounds(copy.source),ref frameReady);
                if(furniture.IsLivePreviewCurrent(candidate))
                {
                    copy.target.enabled=false;
                    continue;
                }
                copy.target.sprite=sprite;
                copy.target.flipX=furniture.GetLivePreviewFlipX(candidate,copy.part);
                if(!sprite){copy.target.enabled=false;continue;}
                copy.target.transform.SetPositionAndRotation(
                    furniture.GetLivePreviewWorldPosition(copy.part,candidate),
                    copy.source.transform.rotation);
                copy.target.transform.localScale=copy.source.transform.lossyScale;
            }
            copy.target.enabled=true;
        }
        if(!frameReady)return false;
        foreach(var occupant in occupants)
            if(occupant&&occupant.gameObject.activeInHierarchy&&occupant.enabled)
                frame=Expand(frame,VisualWorldBounds(occupant),ref frameReady);
        if(!frameReady||!PositionCamera(frame))return false;
        try
        {
#if UNITY_EDITOR
            long before=GC.GetAllocatedBytesForCurrentThread();
            double now=Time.realtimeSinceStartupAsDouble;
            if(lastRenderTime>0)
            {
                double interval=now-lastRenderTime;
                intervalMinimum=Math.Min(intervalMinimum,interval);
                intervalMaximum=Math.Max(intervalMaximum,interval);
            }
            Stopwatch watch=Stopwatch.StartNew();
#endif
            captureCamera.Render();
            renderedFrames++;
#if UNITY_EDITOR
            watch.Stop();
            renderMilliseconds+=watch.Elapsed.TotalMilliseconds;
            allocatedBytes+=GC.GetAllocatedBytesForCurrentThread()-before;
            lastRenderTime=now;
#endif
        }
        finally
        {
            foreach(var copy in copies)if(copy.target)copy.target.enabled=false;
        }
        return true;
    }

    static Bounds Expand(Bounds current,Bounds value,ref bool ready)
    {
        if(!ready){ready=true;return value;}
        current.Encapsulate(value);
        return current;
    }

    static Bounds VisualWorldBounds(SpriteRenderer renderer)
    {
        if(!renderer||!renderer.sprite)return renderer?renderer.bounds:default;
        var vertices=renderer.sprite.vertices;
        if(vertices==null||vertices.Length==0)return renderer.bounds;
        Vector3 min=renderer.transform.TransformPoint(vertices[0]);
        Vector3 max=min;
        for(int i=1;i<vertices.Length;++i)
        {
            var point=renderer.transform.TransformPoint(vertices[i]);
            min=Vector3.Min(min,point);max=Vector3.Max(max,point);
        }
        return new Bounds((min+max)*.5f,max-min);
    }

    bool PositionCamera(Bounds frame)
    {
        float aspect=texture.width/(float)texture.height;
        float vertical=frame.extents.y+.65f;
        float horizontal=frame.extents.x+.55f;
        float size=Mathf.Max(vertical,horizontal/Mathf.Max(.1f,aspect));
        if(!float.IsFinite(size)||size<=0)return false;
        captureCamera.orthographicSize=size;
        captureCamera.transform.rotation=worldCamera.transform.rotation;
        captureCamera.transform.position=new Vector3(
            frame.center.x,frame.center.y+.20f,worldCamera.transform.position.z);
        return true;
    }

    void ConfigureCamera()
    {
        captureCamera.enabled=false;
        captureCamera.orthographic=true;
        int mask=(worldCamera?worldCamera.cullingMask:~0)|(1<<PreviewLayer);
        int ui=LayerMask.NameToLayer("UI");
        if(ui>=0)mask&=~(1<<ui);
        captureCamera.cullingMask=mask;
        captureCamera.clearFlags=CameraClearFlags.SolidColor;
        captureCamera.backgroundColor=Color.clear;
        captureCamera.allowHDR=false;
        captureCamera.allowMSAA=false;
        captureCamera.targetTexture=null;
        captureCamera.nearClipPlane=.1f;
        captureCamera.farClipPlane=1000f;
    }

    bool EnsureTexture()
    {
        if(!output)return false;
        var corners=new Vector3[4];
        output.rectTransform.GetWorldCorners(corners);
        float aspect=Mathf.Max(.1f,Mathf.Abs(corners[3].x-corners[0].x)/
            Mathf.Max(.1f,Mathf.Abs(corners[1].y-corners[0].y)));
        int width=Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(corners[3].x-corners[0].x)),256,512);
        int height=Mathf.Clamp(Mathf.RoundToInt(width/Mathf.Max(.1f,aspect)),128,320);
        if(texture&&texture.width==width&&texture.height==height)
        {
            captureCamera.targetTexture=texture;
            return true;
        }
        if(texture){captureCamera.targetTexture=null;texture.Release();Destroy(texture);}
        texture=new RenderTexture(width,height,16,RenderTextureFormat.ARGB32){
            name="PandaTableLivePreview20",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
            antiAliasing=1,useMipMap=false
        };
        texture.Create();
        captureCamera.targetTexture=texture;
        return texture.IsCreated();
    }

    void InvalidateState(ETableState state)
    {
        dirty=true;rebuild=true;
    }
    void InvalidateService()
    {
        dirty=true;rebuild=true;
    }

    void ReleaseCopies()
    {
        foreach(var copy in copies)
            if(copy.target)Destroy(copy.target.gameObject);
        copies.Clear();
        sources.Clear();
        occupants.Clear();
        if(cloneRoot)Destroy(cloneRoot.gameObject);
        cloneRoot=null;
    }
}
