namespace FfmpegGui.Models
{
    /// <summary>
    /// JPEG 专属编码器选择。**不是** <see cref="Services.EncoderBackend"/> 的扩展：
    /// 前两项映射到既有后端（具体 FFmpeg 编码器名仍由 <see cref="FfmpegOptions.Encoder"/> 携带），
    /// <see cref="EntropyOnly"/> 是 JPEG→JPEG 的系数级熵编码优化，不经过任何重编码器。
    /// </summary>
    public enum JpegEncoderChoice
    {
        /// <summary>常规 JPEG 编码（FFmpeg mjpeg/mjpeg_qsv/... 或 cjpegli）。</summary>
        Ffmpeg = 0,
        /// <summary>常规 JPEG 编码，使用外部 cjpegli。仅作为 UI/预设的稳定标识；实际后端仍是 Cjpegli。</summary>
        Cjpegli = 1,
        /// <summary>仅重写 Huffman 表（jpegtran -copy all -optimize），DCT 系数/量化表/采样/像素不变。</summary>
        EntropyOnly = 2,
    }

    /// <summary>
    /// <see cref="JpegEncoderChoice.EntropyOnly"/> 的优化档位。
    /// <para>Basic = 仅 jpegtran 熵编码优化 + 标准 ICC 归一；Aggressive = 在此基础上做
    /// 文件结构清理（EXIF 缩略图、重复 APP/COM、EOI 尾随数据、Marker Fill Bytes），
    /// 不改 DCT/量化/熵编码数据，不删除 ICC/方向/GainMap/MPF。</para>
    /// </summary>
    public enum JpegEntropyLevel
    {
        Basic = 0,
        Aggressive = 1,
    }
}
