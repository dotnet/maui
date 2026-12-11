using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Graphics)]
[Collection(nameof(GraphicsFontResolverCollection))]
public partial class GraphicsTests : TestBase
{
}

[CollectionDefinition(nameof(GraphicsFontResolverCollection), DisableParallelization = true)]
public class GraphicsFontResolverCollection
{
}