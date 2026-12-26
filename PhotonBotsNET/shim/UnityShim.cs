using System;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public static void DontDestroyOnLoad(Object target) { }
        public static void Destroy(Object obj) { }
        public static void DestroyImmediate(Object obj) { }
    }

    public class Component : Object
    {
        public GameObject gameObject => null;
        public Transform transform => null;
        public T GetComponent<T>() => default;
        public Component GetComponent(Type t) => null;
    }

    public class Behaviour : Component
    {
        public bool enabled { get; set; }
        public bool isActiveAndEnabled => false;
    }

    public class MonoBehaviour : Behaviour
    {
        public void CancelInvoke() { }
        public void InvokeRepeating(string methodName, float time, float repeatRate) { }
        public Coroutine StartCoroutine(System.Collections.IEnumerator routine) => null;
        public void StopCoroutine(Coroutine routine) { }
    }

    public class Coroutine : Object { }

    public class Transform : Component { }

    public class GameObject : Object
    {
        public GameObject() { }
        public GameObject(string name) { this.name = name; }
        public Transform transform => null;
        public bool activeSelf => false;
        public bool activeInHierarchy => false;
        public void SetActive(bool value) { }
        public T AddComponent<T>() where T : Component => default;
        public T GetComponent<T>() => default;
    }

    public static class Debug
    {
        public static void Log(object message) => Console.WriteLine("[UnityLog] " + message);
        public static void Log(object message, Object context) => Console.WriteLine("[UnityLog] " + message);
        public static void LogError(object message) => Console.Error.WriteLine("[UnityError] " + message);
        public static void LogError(object message, Object context) => Console.Error.WriteLine("[UnityError] " + message);
        public static void LogWarning(object message) => Console.WriteLine("[UnityWarn] " + message);
        public static void LogWarning(object message, Object context) => Console.WriteLine("[UnityWarn] " + message);
        public static void LogFormat(string format, params object[] args) => Console.WriteLine("[UnityLog] " + string.Format(format, args));
        public static void LogErrorFormat(string format, params object[] args) => Console.Error.WriteLine("[UnityError] " + string.Format(format, args));
        public static void LogWarningFormat(string format, params object[] args) => Console.WriteLine("[UnityWarn] " + string.Format(format, args));
        public static void LogException(Exception exception) => Console.Error.WriteLine("[UnityException] " + exception);
        public static void LogException(Exception exception, Object context) => Console.Error.WriteLine("[UnityException] " + exception);
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero => new Vector3(0, 0, 0);
        public static Vector3 one => new Vector3(1, 1, 1);
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0, 0, 0, 1);
    }

    public static class Application
    {
        public static bool isPlaying => false;
        public static string unityVersion => "6000.2.9f1";
        public static RuntimePlatform platform => RuntimePlatform.WindowsPlayer;
        public static string persistentDataPath => Environment.CurrentDirectory;
        public static bool runInBackground { get; set; }
    }

    public static class Random
    {
        private static readonly System.Random rng = new System.Random();
        public static int Range(int min, int max) => rng.Next(min, max);
        public static float Range(float min, float max) => (float)(min + rng.NextDouble() * (max - min));
        public static float value => (float)rng.NextDouble();
    }

    public static class Time
    {
        public static float realtimeSinceStartup => (float)(DateTime.UtcNow - System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalSeconds;
        public static float time => realtimeSinceStartup;
        public static float deltaTime => 0.016f;
    }

    public static class Mathf
    {
        public static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
        public static int Clamp(int v, int a, int b) => v < a ? a : (v > b ? b : v);
        public static float Clamp01(float v) => v < 0 ? 0 : (v > 1 ? 1 : v);
    }

    public class WaitForSeconds
    {
        public WaitForSeconds(float seconds) { }
    }

    public class WaitForSecondsRealtime
    {
        public WaitForSecondsRealtime(float seconds) { }
    }

    public class WaitForEndOfFrame { }

    public enum RuntimePlatform
    {
        OSXEditor = 0, OSXPlayer = 1, WindowsPlayer = 2, WindowsEditor = 7,
        IPhonePlayer = 8, Android = 11, LinuxPlayer = 13, LinuxEditor = 16,
        WebGLPlayer = 17, WSAPlayerX86 = 18, PS4 = 25, XboxOne = 27, Switch = 32
    }

    public enum RuntimeInitializeLoadType
    {
        AfterSceneLoad = 0, BeforeSceneLoad = 1, AfterAssembliesLoaded = 2, BeforeSplashScreen = 3, SubsystemRegistration = 4
    }

    [AttributeUsage(AttributeTargets.Method)]
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute() { }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
    public class DisallowMultipleComponent : Attribute { }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class AddComponentMenu : Attribute
    {
        public AddComponentMenu(string menuName) { }
        public AddComponentMenu(string menuName, int order) { }
    }
}
