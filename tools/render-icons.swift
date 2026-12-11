#!/usr/bin/env swift
// Render the OpenClipboard app icon natively at every supported size.
//
// Usage:
//   swift tools/render-icons.swift [output-directory]
//
// The default output directory is src/OpenClipboard.App/Assets/Icons relative
// to the repository root. All shapes are drawn with CoreGraphics at the target
// resolution, so no image is ever upscaled or downscaled from another PNG.

import Foundation
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers

let sizes = [16, 24, 32, 48, 64, 128, 256, 512, 1024]

func color(_ red: CGFloat, _ green: CGFloat, _ blue: CGFloat, _ alpha: CGFloat = 1) -> CGColor {
    CGColor(colorSpace: CGColorSpaceCreateDeviceRGB(),
            components: [red / 255, green / 255, blue / 255, alpha])!
}

let backgroundTop = color(35, 93, 230)
let backgroundBottom = color(32, 86, 223)
let barBlue = color(37, 99, 235)
let white = color(255, 255, 255)

func render(size: Int, to url: URL) {
    let bitmapInfo = CGImageAlphaInfo.premultipliedLast.rawValue
    guard let context = CGContext(data: nil,
                                  width: size,
                                  height: size,
                                  bitsPerComponent: 8,
                                  bytesPerRow: 0,
                                  space: CGColorSpaceCreateDeviceRGB(),
                                  bitmapInfo: bitmapInfo) else {
        fatalError("Could not create CGContext for \(size)px")
    }

    context.clear(CGRect(x: 0, y: 0, width: size, height: size))

    // Work in the original 128x128 design space with a top-left origin.
    let scale = CGFloat(size) / 128
    context.scaleBy(x: scale, y: scale)
    context.translateBy(x: 0, y: 128)
    context.scaleBy(x: 1, y: -1)

    // At menu-bar sizes a fractional pixel edge makes the icon look blurred.
    // Snap edges to the target pixel grid and use a solid fill instead of a
    // gradient, which also turns muddy when compressed into a few pixels.
    let snapToPixels = size <= 48
    let unit = 128 / CGFloat(size)
    func snapped(_ value: CGFloat) -> CGFloat {
        snapToPixels ? round(value / unit) * unit : value
    }
    func rect(_ left: CGFloat, _ top: CGFloat, _ right: CGFloat, _ bottom: CGFloat) -> CGRect {
        let x = snapped(left)
        let y = snapped(top)
        return CGRect(x: x, y: y, width: snapped(right) - x, height: snapped(bottom) - y)
    }
    func point(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
        CGPoint(x: snapped(x), y: snapped(y))
    }

    let useGradient = size > 48
    let solidBlue = color(34, 90, 228)
    let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(),
                              colors: [backgroundTop, backgroundBottom] as CFArray,
                              locations: [0, 1])!

    func fillBlue(_ path: CGPath) {
        if useGradient {
            context.saveGState()
            context.addPath(path)
            context.clip()
            context.drawLinearGradient(gradient,
                                       start: CGPoint(x: 0, y: 0),
                                       end: CGPoint(x: 0, y: 128),
                                       options: [])
            context.restoreGState()
        } else {
            context.setFillColor(solidBlue)
            context.addPath(path)
            context.fillPath()
        }
    }

    // Below 32px the detailed design cannot stay legible: its three 6-unit
    // lines collapse into less than a pixel each. Use simplified geometry
    // authored directly in pixels for the menu-bar sizes instead.
    func px(_ value: CGFloat) -> CGFloat { value * unit }

    let backgroundFrame: CGRect
    let boardFrame: CGRect
    let backgroundRadius: CGFloat
    let boardRadius: CGFloat
    let barRadius: CGFloat
    var barFrames: [CGRect] = []
    var notchPath: CGPath?

    if size == 16 {
        backgroundFrame = CGRect(x: px(1), y: px(1), width: px(14), height: px(14))
        backgroundRadius = px(3)
        boardFrame = CGRect(x: px(5), y: px(4), width: px(6), height: px(8))
        boardRadius = px(1)
        barRadius = 0
        barFrames = [
            CGRect(x: px(6), y: px(6), width: px(4), height: px(1)),
            CGRect(x: px(6), y: px(9), width: px(4), height: px(1)),
        ]
    } else if size == 24 {
        backgroundFrame = CGRect(x: px(2), y: px(2), width: px(20), height: px(20))
        backgroundRadius = px(5)
        boardFrame = CGRect(x: px(7), y: px(6), width: px(10), height: px(13))
        boardRadius = px(2)
        barRadius = px(1)
        barFrames = [CGFloat(10), 13, 16].map {
            CGRect(x: px(9), y: px($0), width: px(6), height: px(1))
        }
        let notch = CGMutablePath()
        notch.move(to: CGPoint(x: px(10), y: px(5)))
        notch.addLine(to: CGPoint(x: px(14), y: px(5)))
        notch.addLine(to: CGPoint(x: px(14), y: px(7)))
        notch.addLine(to: CGPoint(x: px(13), y: px(8)))
        notch.addLine(to: CGPoint(x: px(11), y: px(8)))
        notch.addLine(to: CGPoint(x: px(10), y: px(7)))
        notch.closeSubpath()
        notchPath = notch
    } else {
        backgroundFrame = rect(6, 6, 122, 122)
        backgroundRadius = snapped(28)
        boardFrame = rect(37, 34, 91, 94)
        boardRadius = snapped(7)
        barRadius = snapped(2.5)
        barFrames = [CGFloat(54), 68, 82].map { rect(47, $0, 81, $0 + 6) }
        let notch = CGMutablePath()
        notch.move(to: point(52, 33))
        notch.addLine(to: point(77, 33))
        notch.addLine(to: point(77, 36))
        notch.addQuadCurve(to: point(74, 39), control: point(77, 39))
        notch.addLine(to: point(55, 39))
        notch.addQuadCurve(to: point(52, 36), control: point(52, 39))
        notch.closeSubpath()
        notchPath = notch
    }

    fillBlue(CGPath(roundedRect: backgroundFrame,
                    cornerWidth: backgroundRadius, cornerHeight: backgroundRadius, transform: nil))

    context.setFillColor(white)
    context.addPath(CGPath(roundedRect: boardFrame,
                           cornerWidth: boardRadius, cornerHeight: boardRadius, transform: nil))
    context.fillPath()

    if let notchPath = notchPath {
        fillBlue(notchPath)
    }

    context.setFillColor(barBlue)
    for frame in barFrames {
        context.addPath(CGPath(roundedRect: frame,
                               cornerWidth: barRadius, cornerHeight: barRadius, transform: nil))
        context.fillPath()
    }

    guard let image = context.makeImage() else {
        fatalError("Could not create image for \(size)px")
    }
    guard let destination = CGImageDestinationCreateWithURL(url as CFURL,
                                                            UTType.png.identifier as CFString,
                                                            1, nil) else {
        fatalError("Could not create PNG destination for \(url)")
    }
    CGImageDestinationAddImage(destination, image, nil)
    guard CGImageDestinationFinalize(destination) else {
        fatalError("Could not write \(url)")
    }
}

let arguments = CommandLine.arguments
let root = URL(fileURLWithPath: #file).deletingLastPathComponent().deletingLastPathComponent()
let outputDirectory = arguments.count > 1
    ? URL(fileURLWithPath: arguments[1])
    : root.appendingPathComponent("src/OpenClipboard.App/Assets/Icons")

try FileManager.default.createDirectory(at: outputDirectory, withIntermediateDirectories: true)
for size in sizes {
    let url = outputDirectory.appendingPathComponent("logo-\(size).png")
    render(size: size, to: url)
    print("Rendered \(url.path)")
}

// Keep the 128px resource used by window icons in sync with the generated set.
let logoURL = outputDirectory.deletingLastPathComponent().appendingPathComponent("logo.png")
render(size: 128, to: logoURL)
print("Rendered \(logoURL.path)")
