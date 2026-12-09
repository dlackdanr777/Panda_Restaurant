using UnityEngine;
using UnityEngine.EventSystems;

public class TouchManager : MonoBehaviour
{
    public static TouchManager Instance
    {
        get
        {
            if (_instance == null)
            {
                GameObject obj = new GameObject("TouchManager");
                _instance = obj.AddComponent<TouchManager>();
                DontDestroyOnLoad(obj);
            }

            return _instance;
        }
    }
    private static TouchManager _instance;

    private Canvas _touchCanvas;
    private UITouchImage _touchImage;
    private Camera _mainCamera;
    private bool _isTouching = false;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);

        _touchCanvas = Resources.Load<Canvas>("Manager/TouchManager/TouchCanvas");
        if (_touchCanvas == null)
        {
            Debug.LogError("TouchCanvas 프리팹을 찾을 수 없습니다.");
            enabled = false;
            return;
        }

        _touchCanvas = Instantiate(_touchCanvas, transform);

        _touchImage = Resources.Load<UITouchImage>("Manager/TouchManager/UITouchImage");
        if (_touchImage == null)
        {
            Debug.LogError("UITouchImage 프리팩을 찾을 수 없습니다.");
            enabled = false;
            return;
        }

        _touchImage = Instantiate(_touchImage, _touchCanvas.transform);
        _touchImage.gameObject.SetActive(false);
    }

    private void Start()
    {
        _mainCamera = Camera.main;
    }

    private void Update()
    {
        if (Muks.BackEnd.BackendManager.IsSessionExpired)
        {
            if (_isTouching && _touchImage != null) _touchImage.SetTouch(false);
            _isTouching = false;
            return;
        }
        HandleTouchInput();
    }

    private void HandleTouchInput()
    {
        int touchCount = Input.touchCount;

        // 모바일 터치 처리 (멀티터치 지원)
        if (touchCount > 0)
        {
            // 가장 마지막 터치(가장 큰 fingerId) 찾기
            Touch lastTouch = Input.GetTouch(0);
            for (int i = 1; i < touchCount; i++)
            {
                Touch currentTouch = Input.GetTouch(i);
                if (currentTouch.fingerId > lastTouch.fingerId)
                    lastTouch = currentTouch;
            }
            Vector2 touchPosition = lastTouch.position;

            if (lastTouch.phase == TouchPhase.Began)
            {
                _touchImage.SetTouch(true);
                StartTouch(touchPosition);
            }
            else if (lastTouch.phase == TouchPhase.Moved || lastTouch.phase == TouchPhase.Stationary)
            {
                UpdateTouchPosition(touchPosition);
                _touchImage.SetTouch(true);
            }
            else if (lastTouch.phase == TouchPhase.Ended || lastTouch.phase == TouchPhase.Canceled)
            {
                _touchImage.SetTouch(false);
                Vector3 endPos = GetTouchPosition(touchPosition);
                ObjectPoolManager.SpawnTouchEffect(_touchCanvas.transform, endPos);
                _touchImage.transform.position = endPos;
                _isTouching = false;
            }
        }
        // 마우스 입력 처리 (PC)
        else
        {
            // 마우스 상태에 따라 처리 (UI 체크 제거)
            if (Input.GetMouseButtonDown(0))
            {
                StartTouch(Input.mousePosition);
            }

            else if (Input.GetMouseButtonUp(0))
            {
                _touchImage.SetTouch(false);
                Vector3 endPos = GetTouchPosition(Input.mousePosition);
                ObjectPoolManager.SpawnTouchEffect(_touchCanvas.transform, endPos);
                _touchImage.transform.position = endPos;
                _isTouching = false;
            }


            if (Input.GetMouseButton(0))
            {
                UpdateTouchPosition(Input.mousePosition);
                _touchImage.SetTouch(true);
            }

        }

        if (touchCount == 0 && _isTouching)
        {
            _touchImage.SetTouch(false);
            _isTouching = false;
        }
    }

    private void StartTouch(Vector2 screenPosition)
    {
        _isTouching = true;
        UpdateTouchPosition(screenPosition);
        _touchImage.SetTouch(true);
        _touchImage.StartTouch();
    }

    private void UpdateTouchPosition(Vector2 screenPosition)
    {
        if (_touchCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            _touchImage.transform.position = screenPosition;
        }
        else if (_touchCanvas.renderMode == RenderMode.ScreenSpaceCamera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _touchCanvas.transform as RectTransform,
                screenPosition,
                _touchCanvas.worldCamera,
                out Vector2 localPoint);
                
            _touchImage.transform.position = _touchCanvas.transform.TransformPoint(localPoint);
        }
        else if (_touchCanvas.renderMode == RenderMode.WorldSpace)
        {
            // 월드 스페이스일 경우의 처리
            Ray ray = _mainCamera.ScreenPointToRay(screenPosition);
            RaycastHit hit;
            
            if (Physics.Raycast(ray, out hit))
            {
                _touchImage.transform.position = hit.point;
            }
        }
    }


    private Vector2 GetTouchPosition(Vector2 screenPosition)
    {
        if (_touchCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            return screenPosition;
        }
        else if (_touchCanvas.renderMode == RenderMode.ScreenSpaceCamera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _touchCanvas.transform as RectTransform,
                screenPosition,
                _touchCanvas.worldCamera,
                out Vector2 localPoint);

            return _touchCanvas.transform.TransformPoint(localPoint);
        }
        else if (_touchCanvas.renderMode == RenderMode.WorldSpace)
        {
            // 월드 스페이스일 경우의 처리
            Ray ray = _mainCamera.ScreenPointToRay(screenPosition);
            RaycastHit hit;

            if (Physics.Raycast(ray, out hit))
            {
                return hit.point;
            }
        }

        return Vector2.zero; // 기본값
    }

    // 터치 이미지 숨기기 메서드 (Invoke에서 사용)
    private void HideTouchImage()
    {
        if (_touchImage != null)
            _touchImage.gameObject.SetActive(false);
    }

    // UI 요소 위에 포인터가 있는지 확인 (현재는 사용하지 않음)
    private bool IsPointerOverUI(Vector2 position)
    {
        if (EventSystem.current == null) return false;
        
        PointerEventData eventData = new PointerEventData(EventSystem.current);
        eventData.position = position;
        System.Collections.Generic.List<RaycastResult> results = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(eventData, results);
        
        return results.Count > 0;
    }
}
