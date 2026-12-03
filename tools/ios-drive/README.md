# ios-drive

An XCUITest runner that sends real touches to an app that is already running, on the Simulator or a connected device.

```
xcodebuild build-for-testing -project tools/ios-drive/Drive.xcodeproj -scheme DriveUITests -destination "id=<simulator or device id>" -derivedDataPath <dir> CODE_SIGN_IDENTITY=- CODE_SIGNING_REQUIRED=NO
TEST_RUNNER_ONEAPP_DRIVE_APP=<bundle id> TEST_RUNNER_ONEAPP_DRIVE='tap 100,118; swipe 200,600,200,200; rotate landscape-left' \
  xcodebuild test-without-building -project tools/ios-drive/Drive.xcodeproj -scheme DriveUITests -destination "id=<id>" -derivedDataPath <dir> -only-testing:DriveUITests/DriveTests/testScript
```

The steps are listed at the top of `Drive/DriveTests.swift`. Coordinates are points in the app's window. A device needs the runner signed with a development profile for `dev.recursiveai.oneapp.drive` (the wildcard profile covers it) instead of the ad-hoc settings above.
