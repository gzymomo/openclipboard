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

    let background = CGPath(roundedRect: CGRect(x: 6, y: 6, width: 116, height: 116),
                            cornerWidth: 28, cornerHeight: 28, transform: nil)
    context.saveGState()
    context.addPath(background)
    context.clip()
    let gradient = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(),
                              colors: [backgroundTop, backgroundBottom] as CFArray,
                              locations: [0, 1])!
    context.drawLinearGradient(gradient,
                               start: CGPoint(x: 0, y: 0),
                               end: CGPoint(x: 0, y: 128),
                               options: [])
    context.restoreGState()

    // White board with a shallow rounded notch at the top center.
    let board = CGPath(roundedRect: CGRect(x: 37, y: 34, width: 55, height: 61),
                       cornerWidth: 7, cornerHeight: 7, transform: nil)
    context.setFillColor(white)
    context.addPath(board)
    context.fillPath()

    let notch = CGMutablePath()
    notch.move(to: CGPoint(x: 52, y: 33))
    notch.addLine(to: CGPoint(x: 77, y: 33))
    notch.addLine(to: CGPoint(x: 77, y: 36))
    notch.addQuadCurve(to: CGPoint(x: 74, y: 39), control: CGPoint(x: 77, y: 39))
    notch.addLine(to: CGPoint(x: 55, y: 39))
    notch.addQuadCurve(to: CGPoint(x: 52, y: 36), control: CGPoint(x: 52, y: 39))
    notch.closeSubpath()
    context.saveGState()
    context.addPath(notch)
    context.clip()
    context.drawLinearGradient(gradient,
                               start: CGPoint(x: 0, y: 0),
                               end: CGPoint(x: 0, y: 128),
                               options: [])
    context.restoreGState()

    // Three blue list lines.
    context.setFillColor(barBlue)
    for y in [54, 68, 82] {
        let bar = CGPath(roundedRect: CGRect(x: 47, y: y, width: 35, height: 6),
                         cornerWidth: 2.5, cornerHeight: 2.5, transform: nil)
        context.addPath(bar)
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
