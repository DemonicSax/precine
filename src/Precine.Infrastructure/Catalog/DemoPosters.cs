namespace Precine.Infrastructure.Catalog;
public static class DemoPosters
{
    public static readonly string[] Paths = Enumerable.Range(1, 6).Select(i => $"/media/demo/poster-{i}.svg").ToArray();
}
