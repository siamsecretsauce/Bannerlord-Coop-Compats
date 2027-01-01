namespace SandBox.View.Map
{
    public class MapView
    {
    }

    public class MapScreen : TaleWorlds.ScreenSystem.ScreenBase
    {
        public static MapScreen Instance => null;

        public T GetMapView<T>()
            where T : MapView => null;
    }
}
