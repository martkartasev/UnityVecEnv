import socket

_HIGHEST_PORT = 65535


def is_port_in_use(port, host="127.0.0.1"):
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        return s.connect_ex((host, port)) == 0


def first_free_port(start, host="127.0.0.1"):
    for port in range(start, _HIGHEST_PORT + 1):
        if not is_port_in_use(port, host):
            return port
    raise RuntimeError(f"No free port from {start} upwards.")
