import Foundation
import IOKit.hid

let HIDPP_PAGE = 0xFF43
let SW_ID: UInt8 = 0x0A          // any 1..15; tags our replies as ours
let DEV_IDX: UInt8 = 0xFF        // direct connection
let ROOT_IDX: UInt8 = 0x00
let FEAT_CHANGE_HOST: UInt16 = 0x1814

var inbox: [[UInt8]] = []

func onReport(_ ctx: UnsafeMutableRawPointer?, _ res: IOReturn, _ sender: UnsafeMutableRawPointer?,
              _ type: IOHIDReportType, _ reportID: UInt32,
              _ report: UnsafeMutablePointer<UInt8>, _ length: CFIndex) {
    guard reportID == 0x11, length >= 4, report[3] & 15 == SW_ID else { return }
    inbox.append(Array(UnsafeBufferPointer(start: report, count: max(0, Int(length)))))
}

func devices() -> [IOHIDDevice] {
    let mgr = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
    IOHIDManagerSetDeviceMatching(mgr, [kIOHIDVendorIDKey: 0x046D] as CFDictionary)
    guard let set = IOHIDManagerCopyDevices(mgr) as? Set<IOHIDDevice> else { return [] }
    return Array(set)
}

func name(_ d: IOHIDDevice) -> String {
    (IOHIDDeviceGetProperty(d, kIOHIDProductKey as CFString) as? String) ?? "?"
}
func hasHIDPP(_ d: IOHIDDevice) -> Bool {
    let pairs = IOHIDDeviceGetProperty(d, "DeviceUsagePairs" as CFString) as? [[String: Int]] ?? []
    return pairs.contains { $0["DeviceUsagePage"] == HIDPP_PAGE }
}

func find(_ needle: String) -> IOHIDDevice? {
    let matches = devices().filter { hasHIDPP($0) && name($0).lowercased().contains(needle.lowercased()) }
    return matches.count == 1 ? matches.first : nil
}

let buf = UnsafeMutablePointer<UInt8>.allocate(capacity: 64)

// Returns the reply matching our swId, or nil if the device said nothing.
func call(_ dev: IOHIDDevice, feature: UInt8, function: UInt8, params: [UInt8],
          timeout: Double = 1.0) -> [UInt8]? {
    var report = [UInt8](repeating: 0, count: 20)
    report[0] = 0x11
    report[1] = DEV_IDX
    report[2] = feature
    report[3] = (function << 4) | SW_ID
    for (i, p) in params.enumerated() where i < 16 { report[4 + i] = p }

    inbox.removeAll()
    // The report ID is passed separately AND kept as the first byte, which is
    // what hidapi does on macOS and what these devices expect.
    let rc = report.withUnsafeBufferPointer {
        IOHIDDeviceSetReport(dev, kIOHIDReportTypeOutput, CFIndex(0x11), $0.baseAddress!, 20)
    }
    if rc != kIOReturnSuccess {
        FileHandle.standardError.write("setReport failed rc=0x\(String(format: "%08X", UInt32(bitPattern: rc)))\n".data(using: .utf8)!)
        exit(1)
    }

    let deadline = Date().addingTimeInterval(timeout)
    while Date() < deadline {
        CFRunLoopRunInMode(.defaultMode, 0.05, true)
        if let hit = inbox.first(where: { $0.count >= 4 && $0[2] == feature && $0[3] == report[3] }) { return hit }
    }
    return nil
}

func open(_ dev: IOHIDDevice) -> Bool {
    let rc = IOHIDDeviceOpen(dev, IOOptionBits(kIOHIDOptionsTypeNone))
    if rc != kIOReturnSuccess {
        let hex = String(format: "%08X", UInt32(bitPattern: rc))
        var msg = "cannot open \(name(dev)): rc=0x\(hex)"
        if UInt32(bitPattern: rc) == 0xE00002E2 {
            msg += "\n  Check Input Monitoring for the calling app"
            msg += "\n  (System Settings > Privacy & Security > Input Monitoring)"
        }
        print(msg)
        return false
    }
    IOHIDDeviceRegisterInputReportCallback(dev, buf, 64, onReport, nil)
    IOHIDDeviceScheduleWithRunLoop(dev, CFRunLoopGetCurrent(), CFRunLoopMode.defaultMode.rawValue)
    return true
}

// Root feature: map a feature ID to this device's index for it. 0 means absent.
func featureIndex(_ dev: IOHIDDevice, _ id: UInt16) -> UInt8? {
    guard let r = call(dev, feature: ROOT_IDX, function: 0,
                       params: [UInt8(id >> 8), UInt8(id & 0xFF), 0]) else { return nil }
    if r.count > 2 && r[2] == 0xFF { return nil }        // HID++ 2.0 error reply
    guard r.count > 4, r[4] != 0 else { return nil }
    return r[4]
}

let args = CommandLine.arguments
guard args.count >= 3, ["--hosts", "--switch"].contains(args[1]), !args[2].isEmpty else {
    print("Usage: deskswapper-hid --hosts NAME | --switch NAME SLOT")
    exit(2)
}
guard let dev = find(args[2]) else {
    print("Expected one connected Bluetooth device matching \(args[2]).")
    exit(1)
}
guard open(dev) else { exit(1) }
defer { IOHIDDeviceClose(dev, 0) }
guard let idx = featureIndex(dev, FEAT_CHANGE_HOST),
      let info = call(dev, feature: idx, function: 0, params: []),
      info.count >= 6, info[4] > info[5], info[4] <= 3 else {
    print("No valid Easy-Switch response from \(name(dev)).")
    exit(1)
}
if args[1] == "--hosts" {
    print("\(name(dev)): slot \(info[5] + 1) of \(info[4])")
} else {
    guard args.count == 4, let slot = UInt8(args[3]), slot > 0, slot <= info[4] else {
        print("Invalid slot for \(name(dev)).")
        exit(2)
    }
    // A successful handoff can disconnect before the reply arrives.
    _ = call(dev, feature: idx, function: 1, params: [slot - 1], timeout: 0.4)
}
