namespace MyProject.Video
{
    /// <summary>Piksel cinsinden genişlik x yükseklik (System.Drawing'e bağımlı olmamak için).</summary>
    public struct FrameSize
    {
        public int Width { get; private set; }
        public int Height { get; private set; }

        public FrameSize(int width, int height)
        {
            Width = width;
            Height = height;
        }

        public override string ToString()
        {
            return Width + "x" + Height;
        }
    }
}
