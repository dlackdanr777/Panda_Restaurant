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
        public bool suppressed;
    }

    readonly List<RendererCopy> copies=new();
    readonly HashSet<SpriteRenderer> sources=new();
    readonly Vector3[] corners=new Vector3[4];
    readonly Dictionary<Sprite,Bounds> localBounds=new();
    int screenWidth,screenHeight;
    Vector2 panelSize;
    bool rendering, stopPending;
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
    // Color plane only. Measure depth, alignment and driver overhead in the profiler.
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
        if(rendering)return false;
#if UNITY_EDITOR
        long before=GC.GetAllocatedBytesForCurrentThread();
#endif
        try { return UpdatePreview(data); }
        finally
        {
#if UNITY_EDITOR
            allocatedBytes+=GC.GetAllocatedBytesForCurrentThread()-before;
#endif
        }
    }

    bool UpdatePreview(TableFurnitureData data)
    {
        if(!layout || !layout.furniture || !captureCamera || !output ||
            !layout.furniture.TryGetLivePreviewTable(data,out var targetTable) || !targetTable.TableFurniture)
        {
            Stop();
            return false;
        }
        if(!output.gameObject.activeInHierarchy || captureCamera.CompareTag("MainCamera"))
        {
            Stop();
            return false;
        }
        if(table!=targetTable || furniture!=targetTable.TableFurniture || rebuild || !texture ||
            !texture.IsCreated() || !worldCamera)
        {
            Prepare(targetTable,data);
            if(!texture)return false;
        }
        if(candidate!=data){candidate=data;dirty=true;}
        if(panelSize!=output.rectTransform.rect.size || screenWidth!=Screen.width || screenHeight!=Screen.height)
        {
            if(!EnsureTexture()){Stop();return false;}
            dirty=true;
        }
        float now=Time.unscaledTime;
        if(!dirty && (Time.timeScale==0 || now<nextRender))return Active;
        nextRender=now+1f/Mathf.Max(1,framesPerSecond);
        bool success=false;
        rendering=true;
        dirty=false;
        try { success=RefreshFrame(); }
        finally
        {
            rendering=false;
            if(stopPending)success=false;
            if(!success)Stop();
        }
        if(!success)return false;
        output.texture=texture;
        output.enabled=true;
        return Active;
    }

    public void Stop()
    {
        if(rendering){stopPending=true;return;}
        stopPending=false;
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
        if(captureCamera && !captureCamera.CompareTag("MainCamera"))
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
        localBounds.Clear();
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
        localBounds.Clear();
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
        worldCamera=Camera.main;
        if(!worldCamera) {Stop();return;}
        ConfigureCamera();
        if(!EnsureTexture()) { Stop(); return; }
        output.texture=null;
        output.color=Color.white;
        output.raycastTarget=false;
        output.enabled=false;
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
        bool replace=!furniture.IsLivePreviewCurrent(candidate);
        Bounds frame=default;
        bool frameReady=false;
        int required=0;
        try
        {
            foreach(var copy in copies)
            {
                var source=copy.source;
                var target=copy.target;
                if(!source||!target)return false;
                if(copy.part<3)
                {
                    if(!source.enabled||!source.gameObject.activeInHierarchy||!source.sprite||
                        source.forceRenderingOff)return false;
                    required++;
                    frame=Expand(frame,VisualWorldBounds(source),ref frameReady);
                }
                if(!replace)continue;
                var sprite=furniture.GetLivePreviewSprite(candidate,copy.part);
                if(!sprite)
                {
                    if(copy.part<3)return false;
                    continue;
                }
                CopyRenderer(source,target);
                target.sprite=sprite;
                target.flipX=furniture.GetLivePreviewFlipX(candidate,copy.part);
                if(copy.part==1||copy.part==2)
                    target.sortingLayerID=SortingLayer.NameToID(candidate.IsChairForward?"ForwardChair":"Chair");
                target.transform.SetPositionAndRotation(furniture.GetLivePreviewWorldPosition(copy.part,candidate),
                    source.transform.rotation);
                target.transform.localScale=source.transform.lossyScale;
                target.enabled=true;
            }
            if(required!=3||!frameReady||!PositionCamera(frame))return false;
            // Scope suppression to this synchronous render. No changes to scene layers or active flags.
            if(replace)
                foreach(var copy in copies)
                    if(!copy.source.forceRenderingOff)
                    {
                        copy.suppressed=true;
                        copy.source.forceRenderingOff=true;
                    }
#if UNITY_EDITOR
            double now=Time.realtimeSinceStartupAsDouble;
            if(lastRenderTime>0)
            {
                double interval=now-lastRenderTime;
                intervalMinimum=Math.Min(intervalMinimum,interval);
                intervalMaximum=Math.Max(intervalMaximum,interval);
            }
            long start=Stopwatch.GetTimestamp();
#endif
            captureCamera.Render();
            renderedFrames++;
#if UNITY_EDITOR
            renderMilliseconds+=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
            lastRenderTime=now;
#endif
        }
        finally
        {
            foreach(var copy in copies)
            {
                if(copy.suppressed && copy.source)copy.source.forceRenderingOff=false;
                copy.suppressed=false;
                if(copy.target)copy.target.enabled=false;
            }
        }
        return true;
    }

    static Bounds Expand(Bounds current,Bounds value,ref bool ready)
    {
        if(!ready){ready=true;return value;}
        current.Encapsulate(value);
        return current;
    }

    Bounds VisualWorldBounds(SpriteRenderer renderer)
    {
        var sprite=renderer.sprite;
        if(!localBounds.TryGetValue(sprite,out var bounds))
        {
            var vertices=sprite.vertices;
            if(vertices.Length==0)return renderer.bounds;
            bounds=new Bounds(vertices[0],Vector3.zero);
            for(int i=1;i<vertices.Length;i++)bounds.Encapsulate((Vector3)vertices[i]);
            localBounds.Add(sprite,bounds);
        }
        var t=renderer.transform;
        var c=bounds.center;
        if(renderer.flipX)c.x=-c.x;
        if(renderer.flipY)c.y=-c.y;
        var x=t.TransformVector(Vector3.right*bounds.extents.x);
        var y=t.TransformVector(Vector3.up*bounds.extents.y);
        return new Bounds(t.TransformPoint(c),2f*new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x),
            Mathf.Abs(x.y)+Mathf.Abs(y.y),Mathf.Abs(x.z)+Mathf.Abs(y.z)));
    }

    bool PositionCamera(Bounds frame)
    {
        float aspect=texture.width/(float)texture.height;
        float vertical=frame.extents.y+.95f;
        float horizontal=frame.extents.x+.55f;
        float size=Mathf.Max(vertical,horizontal/Mathf.Max(.1f,aspect));
        if(!float.IsFinite(size)||size<=0)return false;
        captureCamera.orthographicSize=size;
        captureCamera.transform.rotation=worldCamera.transform.rotation;
        captureCamera.transform.position=new Vector3(
            frame.center.x,frame.center.y+.45f,worldCamera.transform.position.z);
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
        panelSize=output.rectTransform.rect.size;
        screenWidth=Screen.width;
        screenHeight=Screen.height;
        output.rectTransform.GetWorldCorners(corners);
        float aspect=Mathf.Max(.1f,Mathf.Abs(corners[3].x-corners[0].x)/
            Mathf.Max(.1f,Mathf.Abs(corners[1].y-corners[0].y)));
        int width=Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(corners[3].x-corners[0].x)),256,512);
        int height=Mathf.Clamp(Mathf.RoundToInt(width/Mathf.Max(.1f,aspect)),128,320);
        if(texture&&texture.IsCreated()&&texture.width==width&&texture.height==height)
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
        dirty=true;
    }
    void InvalidateService()
    {
        dirty=true;
    }

    void ReleaseCopies()
    {
        foreach(var copy in copies)
            if(copy.target)Destroy(copy.target.gameObject);
        copies.Clear();
        sources.Clear();

        if(cloneRoot)Destroy(cloneRoot.gameObject);
        cloneRoot=null;
    }
}
