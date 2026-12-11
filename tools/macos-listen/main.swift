// riffover-listen: hears the music app on macOS for AUTO CHART's one listen (game/src/Audio/MacAudioRecorder.cs).
//
//   riffover-listen [--bundle <bundle id>] [--pid <pid>]
//
// Captures one app's audio with ScreenCaptureKit (macOS 13 or later): the app with that process id or bundle id, or,
// when it isn't found, everything playing except Riffover (the game that started this). Writes 48 kHz stereo float32,
// interleaved, to standard output, with silence where the capture skipped. Reports on standard error, one line each:
//   source app <name>    capturing that app only
//   source system        capturing everything but Riffover
//   started              audio is on its way
//   error <text>         it couldn't (then it exits)
// Stops when standard input closes (the game stopped listening, or quit). Writes nothing to disk.
//
// Built for macOS 13 or later (the game never starts it on older macOS) by CI and the dev build on a Mac (build.sh), and
// placed in Riffover.app/Contents/MacOS. macOS
// asks the player once to allow Riffover in Privacy & Security → Screen & System Audio Recording.

import CoreMedia
import Foundation
import ScreenCaptureKit

let sampleRate = 48_000
let channels = 2

func report(_ line: String) {
    FileHandle.standardError.write((line + "\n").data(using: .utf8)!)
}

func fail(_ text: String) -> Never {
    report("error " + text)
    exit(1)
}

var bundleId: String?
var pid: pid_t?
var args = CommandLine.arguments.dropFirst().makeIterator()
while let arg = args.next() {
    switch arg {
    case "--bundle": bundleId = args.next()
    case "--pid": pid = args.next().flatMap { pid_t($0) }
    default: fail("unknown argument \(arg)")
    }
}

final class Listener: NSObject, SCStreamOutput, SCStreamDelegate {
    private let out = FileHandle.standardOutput
    private var next: Double?  // where the next buffer should start, in seconds
    private var started = false

    func stream(_ stream: SCStream, didOutputSampleBuffer buffer: CMSampleBuffer, of type: SCStreamOutputType) {
        guard type == .audio, buffer.isValid, let samples = interleaved(buffer) else { return }
        if !started {
            started = true
            report("started")
        }

        // Keep time: a gap in the capture (nothing playing) becomes silence, as the other recorders do.
        let pts = CMSampleBufferGetPresentationTimeStamp(buffer).seconds
        if let expected = next, pts.isFinite, pts - expected > 0.005 {
            let frames = min(Int((pts - expected) * Double(sampleRate)), sampleRate * 10)
            write([Float](repeating: 0, count: frames * channels))
        }
        if pts.isFinite {
            next = pts + Double(samples.count / channels) / Double(sampleRate)
        }
        write(samples)
    }

    func stream(_ stream: SCStream, didStopWithError error: Error) {
        fail(describe(error))
    }

    private func write(_ samples: [Float]) {
        samples.withUnsafeBufferPointer { out.write(Data(buffer: $0)) }
    }

    /// The buffer's audio as interleaved stereo float32, whatever layout it came in (planar or interleaved, mono or stereo).
    private func interleaved(_ buffer: CMSampleBuffer) -> [Float]? {
        guard let format = CMSampleBufferGetFormatDescription(buffer),
              let asbd = CMAudioFormatDescriptionGetStreamBasicDescription(format)?.pointee,
              asbd.mFormatFlags & kAudioFormatFlagIsFloat != 0, asbd.mBitsPerChannel == 32
        else { return nil }

        var size = 0
        CMSampleBufferGetAudioBufferListWithRetainedBlockBuffer(
            buffer, bufferListSizeNeededOut: &size, bufferListOut: nil, bufferListSize: 0,
            blockBufferAllocator: nil, blockBufferMemoryAllocator: nil, flags: 0, blockBufferOut: nil)
        guard size > 0 else { return nil }
        let raw = UnsafeMutableRawPointer.allocate(byteCount: size, alignment: MemoryLayout<AudioBufferList>.alignment)
        defer { raw.deallocate() }
        let list = raw.bindMemory(to: AudioBufferList.self, capacity: 1)
        var block: CMBlockBuffer?
        guard CMSampleBufferGetAudioBufferListWithRetainedBlockBuffer(
            buffer, bufferListSizeNeededOut: nil, bufferListOut: list, bufferListSize: size,
            blockBufferAllocator: nil, blockBufferMemoryAllocator: nil,
            flags: kCMSampleBufferFlag_AudioBufferList_Assure16ByteAlignment, blockBufferOut: &block) == noErr
        else { return nil }

        let buffers = UnsafeMutableAudioBufferListPointer(list)
        func floats(_ b: AudioBuffer) -> UnsafeBufferPointer<Float> {
            UnsafeBufferPointer(start: b.mData?.assumingMemoryBound(to: Float.self), count: Int(b.mDataByteSize) / 4)
        }

        if buffers.count >= 2 {
            // Planar: one buffer a channel.
            let left = floats(buffers[0]), right = floats(buffers[1])
            let frames = min(left.count, right.count)
            var result = [Float](repeating: 0, count: frames * channels)
            for i in 0..<frames {
                result[i * 2] = left[i]
                result[i * 2 + 1] = right[i]
            }
            return result
        }

        guard buffers.count == 1 else { return nil }
        let data = floats(buffers[0])
        let inChannels = max(Int(buffers[0].mNumberChannels), 1)
        let frames = data.count / inChannels
        var result = [Float](repeating: 0, count: frames * channels)
        for i in 0..<frames {
            result[i * 2] = data[i * inChannels]
            result[i * 2 + 1] = data[i * inChannels + (inChannels > 1 ? 1 : 0)]
        }
        return result
    }
}

func describe(_ error: Error) -> String {
    let e = error as NSError
    return "\(e.localizedDescription) (\(e.code))"
}

signal(SIGPIPE, SIG_DFL)  // the game closed its end: stop
let listener = Listener()
var stream: SCStream?
let queue = DispatchQueue(label: "riffover-listen.audio")

Task {
    do {
        let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: false)
        guard let display = content.displays.first else { fail("no display to capture from") }

        let target = content.applications.first { app in
            (pid != nil && app.processID == pid!) || (bundleId != nil && app.bundleIdentifier == bundleId!)
        }
        let filter: SCContentFilter
        if let app = target {
            filter = SCContentFilter(display: display, including: [app], exceptingWindows: [])
            report("source app \(app.applicationName)")
        } else {
            let game = content.applications.filter { $0.processID == getppid() }
            filter = SCContentFilter(display: display, excludingApplications: game, exceptingWindows: [])
            report("source system")
        }

        let config = SCStreamConfiguration()
        config.capturesAudio = true
        config.excludesCurrentProcessAudio = true
        config.sampleRate = sampleRate
        config.channelCount = channels
        // Audio is all it's for: the smallest picture, as seldom as allowed.
        config.width = 2
        config.height = 2
        config.minimumFrameInterval = CMTime(value: 1, timescale: 1)

        let s = SCStream(filter: filter, configuration: config, delegate: listener)
        try s.addStreamOutput(listener, type: .audio, sampleHandlerQueue: queue)
        try s.addStreamOutput(listener, type: .screen, sampleHandlerQueue: queue)  // frames dropped; without it ScreenCaptureKit logs every one
        try await s.startCapture()
        stream = s
    } catch {
        fail(describe(error))
    }
}

// The game closes standard input to stop it.
DispatchQueue.global().async {
    while !FileHandle.standardInput.availableData.isEmpty {}
    if let s = stream {
        let done = DispatchSemaphore(value: 0)
        Task {
            try? await s.stopCapture()
            done.signal()
        }
        _ = done.wait(timeout: .now() + 1)
    }
    exit(0)
}

dispatchMain()
