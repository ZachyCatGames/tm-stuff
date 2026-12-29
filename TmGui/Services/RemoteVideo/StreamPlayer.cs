using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using FFmpeg.AutoGen;
using TmLibrary;
using static FFmpeg.AutoGen.ffmpeg;

namespace TmGui.Services.RemoteVideo;

public class StreamPlayer
{
    // SysDVR uses YCbCr / YUV420, but the skia bitmap we're using doesn't support that.
    public const AVPixelFormat TargetDecodingFormat = AVPixelFormat.AV_PIX_FMT_RGBA;

    public FormatConverterContext Converter { get; private set; }

    public DecoderContext Decoder { get; private set; }
    public bool UsingCustomDecoder { get; private set; } = false;

    public string DecoderName { get; private set; }

    private bool converterFirstFrameCheck = false;

    public StreamPlayer(string? preferredDecoderName)
    {
        this.InitializeVideoDecoder(preferredDecoderName);
    }

    public ref struct FrameData
    {
        public int Linesize;
        public IntPtr Pixels;

        public FrameData()
        {
            this.Linesize = -1;
            this.Pixels = default;
        }
    }

    public unsafe FrameData DecodeFrame()
    {
        int ret;

        lock (this.Decoder.CodecLock)
            ret = avcodec_receive_frame(Decoder.CodecContext, Decoder.ReceiveFrame);
        
        if (ret == AVERROR(EAGAIN))
        {
            /* Try again next frame. */
            return new FrameData();
        }
        else if (ret != 0)
        {
            Debug.WriteLine("[RemoteVideo] avcodec_receive_frame: " + ret);
            DebugUtil.DebugBreak();
            return new FrameData();
        }

        /* Check if the decoder output format differs from what we want, setup a format converter if it does. */
        if (!converterFirstFrameCheck && this.Decoder.CodecContext->pix_fmt != AVPixelFormat.AV_PIX_FMT_NONE)
        {
            Debug.WriteLine($"DecoderContext.CodecContext uses pixel format {Decoder.CodecContext->pix_fmt}");

            converterFirstFrameCheck = true;
            if (Decoder.CodecContext->pix_fmt != TargetDecodingFormat)
            {
                this.Converter = InitializeConverter(Decoder.CodecContext);
                Decoder.RenderFrame = Converter.Frame;
            }
        }

        /* Perform format conversion if needed. */
        if (Converter.ConverterContext != null)
        {
            var src = Decoder.ReceiveFrame;
            var dst = Decoder.RenderFrame;
            sws_scale(Converter.ConverterContext, src->data, src->linesize, 0, src->height, dst->data, dst->linesize);
        }
        else
        {
            var toRender = this.Decoder.ReceiveFrame;

            this.Decoder.ReceiveFrame = this.Decoder.RenderFrame;
            this.Decoder.RenderFrame = toRender;
        }

        var f = this.Decoder.RenderFrame;
        return new FrameData()
        {
            Linesize = f->linesize[0],
            Pixels = (IntPtr)f->data[0]
        };
    }

    private unsafe void InitializeVideoDecoder(string? name)
    {
        AVCodec* codec = null;

        if (name is not null)
        {
            codec = avcodec_find_decoder_by_name(name);
            if (codec != null)
                this.UsingCustomDecoder = true;
        }

        if (codec ==  null)
            codec = avcodec_find_decoder(AVCodecID.AV_CODEC_ID_H264);
        
        if (codec == null)
            throw new Exception("Couldn't find any compatible video codecs");
        
        this.Decoder = CreateDecoderContext(codec);
        this.DecoderName = Marshal.PtrToStringAnsi((IntPtr)codec->name);
    }

    private static unsafe DecoderContext CreateDecoderContext(AVCodec* codec)
    {
        if (codec == null)
            throw new Exception("Codec can't be null");
        
        string codecName = Marshal.PtrToStringAnsi((IntPtr)codec->name);

        var codecCtx = avcodec_alloc_context3(codec);
        if (codecCtx == null)
            throw new Exception("Couldn't allocate a codec context");
        
        // sysdvr says ffplay sets these, I'll take their word for it :P
        codecCtx->codec_id = codec->id;
        codecCtx->codec_type = AVMediaType.AVMEDIA_TYPE_VIDEO;
        codecCtx->bit_rate = 0;

        // sysdvr says some decoder needs this, again wil take their word for it :p
        codecCtx->width = StreamInfo.VideoWidth; // TODO
        codecCtx->height = StreamInfo.VideoHeight; // TODO

        var (ex, sz) = LibavUtils.AllocateH264Extradata();
        codecCtx->extradata_size = sz;
        codecCtx->extradata = (byte*)ex.ToPointer();

        int res = avcodec_open2(codecCtx, codec, null);
        Debug.Assert(res == 0);

        AVFrame* pic = av_frame_alloc();
        if (pic == null)
            throw new Exception("Couldn't allocate the decoding frame");
        
        AVFrame* pic2 = av_frame_alloc();
        if (pic == null)
            throw new Exception("Couldn't allocate the decoding frame");

        return new DecoderContext()
        {
            CodecContext = codecCtx,
            RenderFrame = pic,
            ReceiveFrame = pic2,
            Frame1 = pic,
            Frame2 = pic2
        };
    }

    private unsafe static FormatConverterContext InitializeConverter(AVCodecContext* codecCtx)
    {
        AVFrame* dstFrame = null;
        SwsContext* swsCtx = null;

        dstFrame = av_frame_alloc();
        if (dstFrame == null)
            throw new Exception("Couldn't allocate the converted frame");
        
        dstFrame->format = (int)TargetDecodingFormat;
        dstFrame->width = StreamInfo.VideoWidth;
        dstFrame->height = StreamInfo.VideoHeight;

        int res = av_frame_get_buffer(dstFrame, 32);
        Debug.Assert(res == 0);

        swsCtx = sws_getContext(codecCtx->width, codecCtx->height, codecCtx->pix_fmt, dstFrame->width, dstFrame->height, (AVPixelFormat)dstFrame->format, 1, null, null, null);
        if (swsCtx == null)
            throw new Exception("couldn't initialize the converter");
        
        return new FormatConverterContext()
        {
            ConverterContext = swsCtx,
            Frame = dstFrame
        };
    }
}