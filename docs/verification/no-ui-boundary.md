# No-UI Boundary

The no-UI gate protects test and planning modes from accidental real-world side effects.

The following actions must be denied in no-UI mode:

- Keyboard input.
- Mouse input.
- Raw window messages.
- ADB or mobile device commands.
- Browser launch or form submission.
- External network requests.
- Process execution.
- Clipboard mutation.
- Absolute or traversal artifact paths.

No-UI tests are required before enabling real automation drivers.
