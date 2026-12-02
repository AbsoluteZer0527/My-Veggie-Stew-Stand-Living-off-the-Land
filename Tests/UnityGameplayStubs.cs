using System;
using System.Collections.Generic;
// Only Unity/runtime boundary APIs are stubbed. Gameplay state, upgrades and doors use production source.
namespace UnityEngine {
public class Object { public string name; public static implicit operator bool(Object o)=>o!=null; }
public class GameObject:Object { public void SetActive(bool b){} public bool TryGetComponent<T>(out T t) where T:new(){t=new T();return true;} public T AddComponent<T>() where T:new()=>new T(); }
public class MonoBehaviour:Object { public GameObject gameObject=new(); public T GetComponent<T>() where T:new()=>new T(); public static void Destroy(Object o){} public static void DontDestroyOnLoad(Object o){} }
public class ScriptableObject:Object {}
public class Sprite:Object {}
public class Transform:Object {public GameObject gameObject=new();}
public class RectTransform:Transform {}
public struct Vector3 {}
public struct Color { public static Color white=>new(); }
public class PropertyAttribute:Attribute {}
public class HeaderAttribute:PropertyAttribute { public HeaderAttribute(string s){} }
public class TooltipAttribute:PropertyAttribute {public TooltipAttribute(string s){} }
public class MinAttribute:PropertyAttribute {public MinAttribute(float f){} }
public class RangeAttribute:PropertyAttribute {public RangeAttribute(float a,float b){} }
public class TextAreaAttribute:PropertyAttribute {public TextAreaAttribute(int a,int b){} }
public class SerializeField:PropertyAttribute {}
public class DisallowMultipleComponent:PropertyAttribute {}
public class CreateAssetMenuAttribute:PropertyAttribute {public string menuName;}
public static class Time {public static int frameCount;public static float time,deltaTime,timeScale;}
public static class Application {public static bool isEditor=true;}
public static class Debug {public static bool isDebugBuild;}
public static class Random { static System.Random r=new(1); public static int Range(int a,int b)=>r.Next(a,b); }
public static class Mathf { public static int Max(int a,int b)=>Math.Max(a,b); public static float Max(float a,float b)=>Math.Max(a,b); public static int Min(int a,int b)=>Math.Min(a,b); public static float Min(float a,float b)=>Math.Min(a,b);public static float Clamp01(float v)=>Math.Clamp(v,0,1); public static int Clamp(int v,int a,int b)=>Math.Clamp(v,a,b);public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t); }
public static class PlayerPrefs {public static string GetString(string s)=>"";public static int GetInt(string s,int d)=>d;public static void SetString(string a,string b){} }
}
namespace UnityEngine.SceneManagement {public enum LoadSceneMode{Single}public struct Scene {public string name;} public static class SceneManager {public static event Action<Scene,LoadSceneMode> sceneLoaded;public static Scene GetActiveScene()=>new(){name="Kitchen"};public static void LoadScene(string s){} } }
namespace UnityEngine.InputSystem {
public enum Key { None, Digit3 }
public class ButtonControl {public bool isPressed,wasPressedThisFrame;}
public class Keyboard {
    public static Keyboard current;
    public ButtonControl numpadPlusKey=new(),equalsKey=new(),leftShiftKey=new(),rightShiftKey=new();
    readonly Dictionary<Key,ButtonControl> keys=new();
    public ButtonControl this[Key key] {get {if(!keys.ContainsKey(key))keys[key]=new();return keys[key];}}
}}
namespace UnityEngine.EventSystems {
public class PointerEventData {}
public interface IPointerClickHandler {void OnPointerClick(PointerEventData e);}
}
namespace UnityEngine.UI {public enum SelectableDummy {}public class Selectable {public enum Transition{None}}public struct Navigation {public enum Mode{None}public Mode mode;}public class Button:UnityEngine.Object {public UnityEngine.GameObject gameObject=new();public Selectable.Transition transition;public Navigation navigation; public ClickEvent onClick=new();public class ClickEvent{public void AddListener(Action a){}}}}
namespace TMPro {public class TMP_SpriteAsset:UnityEngine.Object {public List<TMP_SpriteAsset> fallbackSpriteAssets;public void UpdateLookupTables(){}} public class TMP_Text:UnityEngine.Object {public TMP_SpriteAsset spriteAsset;public UnityEngine.GameObject gameObject=new();}}
public class KitchenDialogueEffects {public bool FinishTyping()=>false;public void Show(UnityEngine.UI.Button a,TMPro.TMP_Text b,string c,bool d,bool e,UnityEngine.Transform f){}public void Stop(){}public void Tick(float f){} }
public class AudioManager:UnityEngine.Object {public static AudioManager Instance; public void PlaySFX(string s){}public void PlayLoopingSFX(string s){}public void StopLoopingSFX(string s,bool fadeOut=true){} }
public class CurtainTransition {
public static bool IsPlaying;
public static int Transitions;
public static string Destination;
public static void TransitionTo(string s,bool startClosed=false){Transitions++;Destination=s;}
}
public static class PauseMenu {public static bool IsOpen;}
public class CreatureData:UnityEngine.Object {public int bountyPrice;}
