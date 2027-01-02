import CoreGraphics
import Foundation
// usage: wininfo <pid> → "<windowId> <x> <y> <w> <h>" for the pid's largest on-screen layer-0 window, or nothing
let pid = Int32(CommandLine.arguments[1])!
let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
var best: (Int, CGRect)? = nil
for w in list where (w[kCGWindowOwnerPID as String] as? Int32) == pid && (w[kCGWindowLayer as String] as? Int) == 0 {
  if let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b), let id = w[kCGWindowNumber as String] as? Int {
    if best == nil || r.width * r.height > best!.1.width * best!.1.height { best = (id, r) }
  }
}
if let (id, r) = best { print("\(id) \(Int(r.origin.x)) \(Int(r.origin.y)) \(Int(r.width)) \(Int(r.height))") }
