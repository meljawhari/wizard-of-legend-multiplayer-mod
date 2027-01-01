using UnityEngine.SceneManagement;

namespace WolMultiplayer
{
    // The engine makes a new text each time it is asked for the name of a scene, and several stages ask in every frame.
    internal static class ActiveScene
    {
        private static Scene _scene;
        private static int _index;
        private static string _name = "";

        internal static string Name
        {
            get
            {
                var now = SceneManager.GetActiveScene();
                // The index too, should a later scene get the number of one that is gone. Without a name it is not there yet.
                if (_name.Length > 0 && now == _scene && now.buildIndex == _index) return _name;
                _scene = now;
                _index = now.buildIndex;
                return _name = now.name ?? "";
            }
        }
    }
}
