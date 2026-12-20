class ProtocolError(RuntimeError):
    pass


class ProtocolMismatchError(ProtocolError):
    def __init__(self, unity_version: int, supported_version: int):
        self.unity_version = unity_version
        self.supported_version = supported_version
        super().__init__(
            f"Unity speaks protocol version {unity_version}, this Python package speaks version "
            f"{supported_version}. Install the same unity-vecenv version in Python as the Unity package."
        )
