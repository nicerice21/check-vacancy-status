namespace Gateway.Tests;

public sealed class SerialPortLocatorTests
{
    [Theory]
    [InlineData("USB Serial Port (COM9)", "COM9")]
    [InlineData("USB Serial Port (COM12)", "COM12")]
    [InlineData("Bluetooth リンク経由の標準シリアル (COM3)", "COM3")]
    public void Extracts_port_name(string deviceName, string expected)
    {
        Assert.True(SerialPortLocator.TryExtractPortName(deviceName, out var portName));
        Assert.Equal(expected, portName);
    }

    [Theory]
    [InlineData("USB Serial Port")]
    [InlineData("COM9")]
    [InlineData("USB Serial Port (COM9")]
    public void Returns_false_without_port_name(string deviceName)
    {
        Assert.False(SerialPortLocator.TryExtractPortName(deviceName, out _));
    }
}
