import XCTest

// Sends real touches to an app that is already running, from a script in the environment (ONEAPP_DRIVE), one step per line or ';':
//   tap X,Y                 a finger down and up at a point in the app's window (points)
//   press X,Y SECONDS       a long press
//   swipe X1,Y1,X2,Y2       a drag; SECONDS may follow
//   type TEXT               typing on the on-screen keyboard, key by key
//   rotate portrait|landscape-left|landscape-right
//   home                    the Home button (the app goes to the background)
//   activate                bring the app back to the front
//   springboard NAME        go Home and tap the app's icon labelled NAME on the home screen, as a person starts it (a first step of this kind
//                           also skips the direct activation below)
//   shot NAME               attach a screenshot of the whole screen to the test result as NAME
//   wait SECONDS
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
            case "type": typeText(app, arg)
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
                let icon = board.icons[arg]
                XCTAssertTrue(icon.waitForExistence(timeout: 10), "no icon named \(arg) on the home screen")
                shot("home-screen")
                icon.tap()
                XCTAssertTrue(app.wait(for: .runningForeground, timeout: 20), "the app did not come to the front after its icon was tapped")
            case "wait": Thread.sleep(forTimeInterval: Double(arg) ?? 1)
            default: XCTFail("unknown step \(step)")
            }
        }
        print("drive: done")
    }

    // Typing goes through the on-screen keyboard when there is one, key by key, so the touches are real; the app does not expose its
    // text fields to the accessibility service, which typeText needs to find the focused element.
    private func typeText(_ app: XCUIApplication, _ text: String) {
        let keyboard = app.keyboards.firstMatch
        if !keyboard.waitForExistence(timeout: 5) { app.typeText(text); return }
        for ch in text {
            let name = ch == " " ? "space" : String(ch)
            let key = keyboard.keys[name]
            if key.exists { key.tap(); continue }
            // Punctuation and digits live on the second page.
            let more = keyboard.keys["more"]
            if more.exists { more.tap() }
            let k2 = keyboard.keys[name]
            XCTAssertTrue(k2.exists, "no key for \(name)")
            k2.tap()
            let letters = keyboard.keys["more"]
            if letters.exists { letters.tap() }
        }
    }

    private func shot(_ name: String) {
        let a = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        a.name = name
        a.lifetime = .keepAlways
        add(a)
    }

    private func point(_ app: XCUIApplication, _ text: String) -> XCUICoordinate {
        let c = text.split(separator: ",").compactMap { Double($0.trimmingCharacters(in: .whitespaces)) }
        XCTAssertGreaterThanOrEqual(c.count, 2, "a point is X,Y")
        return app.coordinate(withNormalizedOffset: .zero).withOffset(CGVector(dx: c[0], dy: c[1]))
    }
}
