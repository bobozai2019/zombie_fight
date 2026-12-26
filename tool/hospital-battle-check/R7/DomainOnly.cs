// The balance run links the actual Unity domain. Preview serialization is deliberately excluded.
namespace Expedition {public enum Job { 战士, 爆破手, 护士, 狙击手 }}
namespace UnityEngine {
 public static class Random {public static int Range(int lo,int hi)=>8468;}
 public static class JsonUtility {
 public static string ToJson(object x)=>throw new NotSupportedException("Use Unity tests for JSON");
 public static T FromJson<T>(string x)=>throw new NotSupportedException("Use Unity tests for JSON");
 }}
