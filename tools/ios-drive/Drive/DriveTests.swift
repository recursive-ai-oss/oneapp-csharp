import XCTest

// Sends real touches to an app that is already running, from a script in the environment (ONEAPP_DRIVE), one step per line or ';':
//   tap X,Y                 a finger down and up at a point in the app's window (points)
//   press X,Y SECONDS       a long press
//   swipe X1,Y1,X2,Y2       a drag; SECONDS may follow
//   type TEXT               typeText into the element that has keyboard focus (the app exposes its focused field to the accessibility service)
//   tapl LABEL              (an underscore stands for a space) tap the element with that accessibility label (or identifier); _ stands for a space in a label
//   taplast LABEL           tap the last button with that label (the topmost: a sheet's button over a page button of the same name)
//   expect LABEL [VALUE]    (_ is a space in LABEL) fail unless an element with that label exists (and, with VALUE, holds that value); prints its type and value
//   tree                    print the app's accessibility tree
//   rotate portrait|landscape-left|landscape-right
//   home                    the Home button (the app goes to the background)
//   activate                bring the app back to the front
//   springboard NAME        go Home and tap the app's icon labelled NAME on the home screen, as a person starts it (a first step of this kind
//                           also skips the direct activation below)
//   shot NAME               attach a screenshot of the whole screen to the test result as NAME, and write it to ONEAPP_DRIVE_SHOTS/oneapp-drive-NAME.png
//   item NAME               tap the entry called NAME (a file name, extension dot and all) in a document picker's list
//   nav A,B,C              taps each named element in turn when it shows up within a few seconds and skips it when it does not (a document
//                           picker opens where it was last left, so a path of tabs and folders is only followed as far as it is still needed)
//   alert PREFIX            tap the button of a system alert (SpringBoard's permission prompts) whose label starts with PREFIX (_ is a space)
//   banner                  tap the notification banner SpringBoard shows
//   bannerbutton LABEL     long-press the notification banner so it expands, then tap its action button called LABEL
//   wait SECONDS
//   waitfile PATH           wait until that file exists (at most two minutes); another process creates it when the app should go on
// ONEAPP_DRIVE_APP is the app's bundle identifier. Every step is logged to the test output.
final class DriveTests: XCTestCase {
    override func setUp() { continueAfterFailure = false }

    func testScript() throws {
        let env = ProcessInfo.processInfo.environment
        let id = env["ONEAPP_DRIVE_APP"] ?? ""
        XCTAssertFalse(id.isEmpty, "ONEAPP_DRIVE_APP names the app to drive")
        let app = XCUIApplication(bundleIdentifier: id)
        let steps = (env["ONEAPP_DRIVE"] ?? "").split(whereSeparator: { $0 == ";" || $0 == "\n" }).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        if !(steps.first?.hasPrefix("springboard") ?? false) {
            app.activate()
            XCTAssertTrue(app.wait(for: .runningForeground, timeout: 20), "the app is not in the foreground")
        }
        for step in steps {
            let word = step.split(separator: " ", maxSplits: 1).map(String.init)
            let arg = word.count > 1 ? word[1] : ""
            print("drive: \(step)")
            switch word[0] {
            case "tap": point(app, arg).tap()
            case "press":
                let p = arg.split(separator: " ").map(String.init)
                point(app, p[0]).press(forDuration: p.count > 1 ? Double(p[1]) ?? 1 : 1)
            case "swipe":
                let p = arg.split(separator: " ").map(String.init)
                let c = p[0].split(separator: ",").compactMap { Double($0) }
                XCTAssertEqual(c.count, 4, "swipe takes X1,Y1,X2,Y2")
                point(app, "\(c[0]),\(c[1])").press(forDuration: 0.05, thenDragTo: point(app, "\(c[2]),\(c[3])"))
            case "type":
                // The focused text field is an element, so typeText finds it; the call fails when nothing has keyboard focus.
                XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5), "no keyboard is up")
                app.typeText(arg)
            case "tapl":
                let el = element(app, arg.replacingOccurrences(of: "_", with: " "))
                XCTAssertTrue(el.waitForExistence(timeout: 10), "no element labelled \(arg)")
                el.tap()
            case "taplast":
                // The button drawn last with that label: a sheet over the page can carry a control labelled as one of the page's (the document picker's Save over the page's Save).
                let pred = NSPredicate(format: "label == %@", arg.replacingOccurrences(of: "_", with: " "))
                XCTAssertTrue(app.buttons.matching(pred).firstMatch.waitForExistence(timeout: 10), "no button labelled \(arg)")
                let all = app.buttons.matching(pred).allElementsBoundByIndex
                print("drive: \(all.count) buttons labelled \(arg), frames \(all.map { $0.frame })")
                all.last!.tap()
            case "expect":
                let p = arg.split(separator: " ", maxSplits: 1).map(String.init)
                let el = element(app, p[0].replacingOccurrences(of: "_", with: " "))
                XCTAssertTrue(el.waitForExistence(timeout: 10), "no element labelled \(p[0])")
                print("drive: found \(p[0]) type=\(el.elementType.rawValue) value=\(String(describing: el.value ?? "")) frame=\(el.frame)")
                if p.count > 1 { XCTAssertEqual(el.value as? String, p[1], "value of \(p[0])") }
            case "tree": print("drive: tree\n" + app.debugDescription)
            case "rotate":
                switch arg {
                case "portrait": XCUIDevice.shared.orientation = .portrait
                case "landscape-left": XCUIDevice.shared.orientation = .landscapeLeft
                case "landscape-right": XCUIDevice.shared.orientation = .landscapeRight
                default: XCTFail("unknown orientation \(arg)")
                }
            case "home": XCUIDevice.shared.press(.home)
            case "activate": app.activate()
            case "shot": shot(arg)
            case "springboard":
                XCUIDevice.shared.press(.home)
                let board = XCUIApplication(bundleIdentifier: "com.apple.springboard")
                // An iPad can show the app twice (home page and the Dock's recents), so take the first.
                let icon = board.icons.matching(identifier: arg).firstMatch
                XCTAssertTrue(icon.waitForExistence(timeout: 10), "no icon named \(arg) on the home screen")
                shot("home-screen")
                icon.tap()
                XCTAssertTrue(app.wait(for: .runningForeground, timeout: 20), "the app did not come to the front after its icon was tapped")
            case "item":
                // A picker's cell reads like VoiceOver: the extension's dot spoken as ", ".
                let spoken = arg.replacingOccurrences(of: ".", with: ", ")
                let cell = app.cells.matching(NSPredicate(format: "label BEGINSWITH %@ OR identifier BEGINSWITH %@", spoken, spoken)).firstMatch
                if !cell.waitForExistence(timeout: 20) { print("drive: tree\n" + app.debugDescription) }
                XCTAssertTrue(cell.exists, "no item named \(arg)")
                cell.tap()
            case "nav":
                for name in arg.split(separator: ",") {
                    let label = name.replacingOccurrences(of: "_", with: " ")
                    // A list entry first (a cell's label continues after the name: "pk, folder, 3 items"; tapping only the text inside a folder's cell does not open it), else a tab or button by its label.
                    var el = app.cells.matching(NSPredicate(format: "label BEGINSWITH %@ OR identifier BEGINSWITH %@", label, label)).firstMatch
                    if !el.waitForExistence(timeout: 1.5) {
                        el = element(app, label)
                        if !el.waitForExistence(timeout: 4) { continue }
                    }
                    el.tap()
                    Thread.sleep(forTimeInterval: 1.5)
                }
            case "alert":
                let board = XCUIApplication(bundleIdentifier: "com.apple.springboard")
                let prefix = arg.replacingOccurrences(of: "_", with: " ")
                let button = board.alerts.buttons.matching(NSPredicate(format: "label BEGINSWITH[c] %@", prefix)).firstMatch
                XCTAssertTrue(button.waitForExistence(timeout: 20), "no alert button starting with \(arg)")
                button.tap()
            case "banner":
                let board = XCUIApplication(bundleIdentifier: "com.apple.springboard")
                let banner = board.otherElements["Notification"].firstMatch
                XCTAssertTrue(banner.waitForExistence(timeout: 10), "no notification banner")
                banner.tap()
            case "bannerbutton":
                let board = XCUIApplication(bundleIdentifier: "com.apple.springboard")
                let banner = board.otherElements["Notification"].firstMatch
                XCTAssertTrue(banner.waitForExistence(timeout: 10), "no notification banner")
                banner.press(forDuration: 1.5)
                let button = board.buttons[arg.replacingOccurrences(of: "_", with: " ")].firstMatch
                if !button.waitForExistence(timeout: 5) { print("drive: tree\n" + board.debugDescription) }
                XCTAssertTrue(button.exists, "no banner button \(arg)")
                shot("banner-expanded")
                button.tap()
            case "wait": Thread.sleep(forTimeInterval: Double(arg) ?? 1)
            case "waitfile":
                // Waits (up to two minutes) until a file exists: how a run that needs something done from outside, such as a push sent at the right moment, says "now".
                let deadline = Date().addingTimeInterval(120)
                while !FileManager.default.fileExists(atPath: arg) && Date() < deadline { Thread.sleep(forTimeInterval: 0.25) }
                XCTAssertTrue(FileManager.default.fileExists(atPath: arg), "\(arg) never appeared")
            default: XCTFail("unknown step \(step)")
            }
        }
        print("drive: done")
    }

    // An element by accessibility label: a control first (a button and a title may share a label), then any element, then by identifier.
    private func element(_ app: XCUIApplication, _ label: String) -> XCUIElement {
        let pred = NSPredicate(format: "label == %@", label)
        for type in [XCUIElement.ElementType.button, .textField, .textView, .searchField, .secureTextField, .switch, .link, .other, .any] {
            let all = app.descendants(matching: type).matching(pred)
            let found = all.firstMatch
            if found.exists { return found }
        }
        return app.descendants(matching: .any).matching(NSPredicate(format: "identifier == %@", label)).firstMatch
    }

    private func shot(_ name: String) {
        let a = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        a.name = name
        a.lifetime = .keepAlways
        add(a)
        // Also as a file, so a script that does not read result bundles can look at it (ONEAPP_DRIVE_SHOTS names the folder; default /tmp).
        let folder = ProcessInfo.processInfo.environment["ONEAPP_DRIVE_SHOTS"] ?? "/tmp"
        try? XCUIScreen.main.screenshot().pngRepresentation.write(to: URL(fileURLWithPath: "\(folder)/oneapp-drive-\(name).png"))
    }

    private func point(_ app: XCUIApplication, _ text: String) -> XCUICoordinate {
        let c = text.split(separator: ",").compactMap { Double($0.trimmingCharacters(in: .whitespaces)) }
        XCTAssertGreaterThanOrEqual(c.count, 2, "a point is X,Y")
        return app.coordinate(withNormalizedOffset: .zero).withOffset(CGVector(dx: c[0], dy: c[1]))
    }
}
