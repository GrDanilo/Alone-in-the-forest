using UnityEngine;
using UnityEngine.SceneManagement;

namespace Forest.Phone
{
    internal static class SessionLoader
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            SceneManager.sceneLoaded-=Loaded;
            SceneManager.sceneLoaded+=Loaded;
        }
        static void Loaded(Scene scene,LoadSceneMode mode)
        {
            if(scene.name!="SampleScene" && scene.name!="TestMap") return;
            var instance=Object.Instantiate(Resources.Load<GameObject>("OperatorConsole"));
            SceneManager.MoveGameObjectToScene(instance,scene);
        }
    }
}
