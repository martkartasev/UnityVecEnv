import numbers
from dataclasses import dataclass
from typing import Dict, Mapping, Sequence, Tuple

import numpy as np
from google.protobuf.message import DecodeError
from gymnasium import spaces
from gymnasium.vector import AutoresetMode

from unity_vecenv.protocol.errors import ProtocolMismatchError
from unity_vecenv.protocol.messages import (
    CustomInfo,
    EnvironmentDescription,
    EnvironmentParameterValue,
    InitializeRequest,
    ObservationBatch,
    ResetRequest,
    ResetResult,
    StepRequest,
    StepResult,
)
from unity_vecenv.protocol.protobuf import communication_pb2 as wire
from unity_vecenv.protocol.protobuf.spaces import space_from_repeated, visual_spaces_from_repeated

PROTOCOL_VERSION = wire.PROTOCOL_VERSION_CURRENT

_FLOAT32_LE = np.dtype("<f4")
_INT32_LE = np.dtype("<i4")
_BOOL = np.dtype(np.bool_)
_VALUE_TYPE_NAMES = {_FLOAT32_LE: "float32", _INT32_LE: "int32", _BOOL: "boolean"}
_UNRANGED_LOW = -1.0
_UNRANGED_HIGH = 1.0

_AUTORESET_MODES = {
    AutoresetMode.NEXT_STEP: wire.AUTO_RESET_MODE_NEXT_STEP,
    AutoresetMode.SAME_STEP: wire.AUTO_RESET_MODE_SAME_STEP,
}


@dataclass(frozen=True)
class _CustomInfoSection:
    keys_field: str
    values_field: str
    present_field: str
    wire_dtype: np.dtype
    dtype: type
    value_shape: Tuple[int, ...] = ()


_CUSTOM_INFO_SECTIONS = (
    _CustomInfoSection("keys", "values_f32", "present", _FLOAT32_LE, np.float32),
    _CustomInfoSection("keys_i32", "values_i32", "present_i32", _INT32_LE, np.int32),
    _CustomInfoSection("keys_bool", "values_bool", "present_bool", _BOOL, np.bool_),
    _CustomInfoSection("keys_vector3", "values_vector3_f32", "present_vector3", _FLOAT32_LE, np.float32, (3,)),
    _CustomInfoSection("keys_quaternion", "values_quaternion_f32", "present_quaternion", _FLOAT32_LE, np.float32, (4,)),
)


class ProtobufSerializer:
    content_type = "application/x-protobuf"

    def serialize_initialize_request(self, request: InitializeRequest) -> bytes:
        message = wire.InitializeRequest(
            protocol_version=PROTOCOL_VERSION,
            auto_reset_mode=_AUTORESET_MODES[request.autoreset_mode],
            num_envs=request.num_envs,
            scene_name=request.scene_name,
            reload_scene=request.reload_scene,
        )
        message.parameters.extend(_encode_parameter(key, value) for key, value in request.parameters.items())
        return message.SerializeToString()

    def deserialize_initialize_response(self, payload: bytes) -> EnvironmentDescription:
        response = _parse(wire.InitializeResponse, payload, "initialize")
        if response.protocol_version != PROTOCOL_VERSION:
            raise ProtocolMismatchError(response.protocol_version, PROTOCOL_VERSION)

        return EnvironmentDescription(
            num_envs=int(response.num_envs),
            action_space=space_from_repeated(
                response.single_action_space,
                prefix="action",
                default_low=_UNRANGED_LOW,
                default_high=_UNRANGED_HIGH,
            ),
            state_observation_space=space_from_repeated(
                response.single_observation_space,
                prefix="obs",
                default_low=_UNRANGED_LOW,
                default_high=_UNRANGED_HIGH,
            ),
            visual_observation_spaces=visual_spaces_from_repeated(response.single_visual_observation_space),
            parameters=_decode_parameters(response.parameters),
        )

    def serialize_reset_request(self, request: ResetRequest) -> bytes:
        message = wire.ResetRequest()
        for index, seed in enumerate(request.seeds):
            if seed is None and request.initial_values is None:
                continue
            parameters = message.envs_to_reset.add(index=index)
            if request.initial_values is not None:
                parameters.continuous.extend(_float_row(request.initial_values[index]))
            if seed is not None:
                parameters.seed = seed
        return message.SerializeToString()

    def deserialize_reset_response(self, payload: bytes, description: EnvironmentDescription) -> ResetResult:
        response = _parse(wire.ResetResponse, payload, "reset")
        num_envs = description.num_envs
        custom_indices = _decode_indices(response.custom_indices_i32, num_envs, "custom_indices_i32")
        return ResetResult(
            observation=_decode_observation(response.observation, num_envs, description.visual_observation_spaces),
            custom_info=_decode_custom_info(response.custom, custom_indices, num_envs),
        )

    def serialize_step_request(self, request: StepRequest) -> bytes:
        message = wire.StepRequest(physics_steps=request.physics_steps, time_scale=float(request.time_scale))
        message.ui_strings.extend(request.ui_strings)

        actions = request.actions
        continuous = None if actions.continuous is None else np.asarray(actions.continuous, dtype=np.float32)
        discrete = None if actions.discrete is None else np.asarray(actions.discrete).astype(np.int64)
        for index in range(actions.num_envs):
            action = message.actions.add()
            if continuous is not None:
                action.continuous.extend(continuous[index].ravel().tolist())
            if discrete is not None:
                action.discrete.extend(discrete[index].ravel().tolist())
        return message.SerializeToString()

    def deserialize_step_response(self, payload: bytes, description: EnvironmentDescription) -> StepResult:
        response = _parse(wire.StepResponse, payload, "step")
        num_envs = description.num_envs
        visual_spaces = description.visual_observation_spaces

        observation = _decode_observation(response.observation, num_envs, visual_spaces)
        rewards = _decode_buffer(response.rewards_f32, _FLOAT32_LE, num_envs, "rewards_f32").astype(np.float32)
        terminated = _decode_buffer(response.dones, _BOOL, num_envs, "dones").copy()
        truncated = _decode_buffer(response.truncates, _BOOL, num_envs, "truncates").copy()
        custom_indices = _decode_indices(response.custom_indices_i32, num_envs, "custom_indices_i32")
        custom_info = _decode_custom_info(response.custom, custom_indices, num_envs)
        final_indices = _decode_indices(response.final_indices_i32, num_envs, "final_indices_i32")
        final_observation = _decode_final_observation(
            response.final_info.final_observation,
            final_indices,
            observation,
            visual_spaces,
        )

        has_final_observation = np.zeros((num_envs,), dtype=np.bool_)
        has_final_observation[final_indices] = True
        return StepResult(
            observation=observation,
            rewards=rewards,
            terminated=terminated,
            truncated=truncated,
            custom_info=custom_info,
            final_observation=final_observation,
            has_final_observation=has_final_observation,
        )


def _parse(message_type, payload: bytes, name: str):
    try:
        return message_type.FromString(payload)
    except DecodeError as exc:
        raise RuntimeError(f"Failed to deserialize {name} response") from exc


def _encode_parameter(key: str, value: EnvironmentParameterValue) -> wire.EnvironmentParameter:
    parameter = wire.EnvironmentParameter(key=key)
    if isinstance(value, str):
        parameter.string_value = value
    elif isinstance(value, numbers.Integral):
        parameter.int_value = int(value)
    elif isinstance(value, numbers.Real):
        parameter.float_value = float(value)
    else:
        raise TypeError(
            f"Unsupported environment parameter '{key}' value type {type(value).__name__}; "
            "expected str, int, or float."
        )
    return parameter


def _decode_parameters(parameters: Sequence[wire.EnvironmentParameter]) -> Dict[str, EnvironmentParameterValue]:
    decoded: Dict[str, EnvironmentParameterValue] = {}
    for parameter in parameters:
        key = parameter.key.strip()
        if not key:
            raise RuntimeError("Environment parameter key cannot be empty.")
        if key in decoded:
            raise RuntimeError(f"Duplicate environment parameter key '{key}'.")

        value_field = parameter.WhichOneof("value")
        if value_field == "string_value":
            decoded[key] = str(parameter.string_value)
        elif value_field == "float_value":
            decoded[key] = float(parameter.float_value)
        elif value_field == "int_value":
            decoded[key] = int(parameter.int_value)
        else:
            raise RuntimeError(f"Environment parameter '{key}' is missing a typed value.")
    return decoded


def _float_row(values) -> list:
    return np.asarray(values, dtype=np.float32).ravel().tolist()


def _decode_buffer(payload: bytes, dtype: np.dtype, expected_size: int, field_name: str) -> np.ndarray:
    if len(payload) % dtype.itemsize != 0:
        raise RuntimeError(f"{field_name} payload length {len(payload)} is not divisible by {dtype.itemsize}.")

    array = np.frombuffer(payload, dtype=dtype)
    if array.size != expected_size:
        raise RuntimeError(f"{field_name} has {array.size} {_VALUE_TYPE_NAMES[dtype]} values, expected {expected_size}.")
    return array


def _decode_indices(payload: bytes, num_envs: int, field_name: str) -> np.ndarray:
    indices = _decode_buffer(payload, _INT32_LE, len(payload) // _INT32_LE.itemsize, field_name).astype(np.int64)
    if np.any(indices < 0) or np.any(indices >= num_envs):
        raise RuntimeError(f"{field_name} contains indices outside [0, {num_envs}).")
    if indices.size != np.unique(indices).size:
        raise RuntimeError(f"{field_name} contains duplicate indices.")
    return indices


def _decode_observation(
    observation: wire.BatchedObservation,
    num_envs: int,
    visual_spaces: Mapping[str, spaces.Box],
) -> ObservationBatch:
    reported_envs = int(observation.num_envs or num_envs)
    if reported_envs != num_envs:
        raise RuntimeError(f"Batched observation reports {reported_envs} envs, expected {num_envs}.")

    continuous_size = int(observation.continuous_size)
    discrete_size = int(observation.discrete_size)
    continuous = _decode_buffer(
        observation.continuous_f32,
        _FLOAT32_LE,
        num_envs * continuous_size,
        "observation.continuous_f32",
    ).reshape((num_envs, continuous_size)).astype(np.float32)
    discrete = _decode_buffer(
        observation.discrete_i32,
        _INT32_LE,
        num_envs * discrete_size,
        "observation.discrete_i32",
    ).reshape((num_envs, discrete_size)).astype(np.int32)

    return ObservationBatch(
        continuous=continuous,
        discrete=discrete,
        visual=_decode_visual_observations(observation.visual, num_envs, visual_spaces),
    )


def _decode_visual_observations(
    visual_payloads: Sequence[wire.BatchedVisualObservation],
    num_envs: int,
    visual_spaces: Mapping[str, spaces.Box],
) -> Dict[str, np.ndarray]:
    if not visual_spaces and len(visual_payloads) != 0:
        raise RuntimeError("Received visual observations but no visual observation spaces were negotiated.")

    payloads = {}
    for visual in visual_payloads:
        if visual.name in payloads:
            raise RuntimeError(f"Duplicate visual observation payload for '{visual.name}'.")
        payloads[visual.name] = visual.data

    unknown = set(payloads) - set(visual_spaces)
    if unknown:
        raise RuntimeError(f"Received unknown visual observation payloads: {sorted(unknown)}")

    decoded = {}
    for key, visual_space in visual_spaces.items():
        if key not in payloads:
            raise RuntimeError(f"Missing visual observation payload for '{key}'.")
        expected = int(np.prod(visual_space.shape, dtype=np.int64)) * num_envs
        array = np.frombuffer(payloads[key], dtype=visual_space.dtype)
        if array.size != expected:
            raise RuntimeError(f"Visual observation '{key}' has {array.size} values, expected {expected}.")
        decoded[key] = array.reshape((num_envs,) + visual_space.shape).copy()
    return decoded


def _decode_final_observation(
    final_observation: wire.BatchedObservation,
    final_indices: np.ndarray,
    observation: ObservationBatch,
    visual_spaces: Mapping[str, spaces.Box],
) -> ObservationBatch:
    dense = ObservationBatch(
        continuous=np.zeros_like(observation.continuous),
        discrete=np.zeros_like(observation.discrete),
        visual={key: np.zeros_like(value) for key, value in observation.visual.items()},
    )

    if final_indices.size == 0:
        if int(final_observation.num_envs) != 0:
            raise RuntimeError("final_info has payload data but no indices.")
        return dense

    sparse = _decode_observation(final_observation, int(final_indices.size), visual_spaces)
    _scatter_rows(dense.continuous, sparse.continuous, final_indices, "final_observation continuous")
    _scatter_rows(dense.discrete, sparse.discrete, final_indices, "final_observation discrete")
    for key, values in sparse.visual.items():
        _scatter_rows(dense.visual[key], values, final_indices, f"final_observation visual '{key}'")
    return dense


def _scatter_rows(destination: np.ndarray, rows: np.ndarray, indices: np.ndarray, name: str) -> None:
    if destination.shape[1:] != rows.shape[1:]:
        raise RuntimeError(f"{name} has row shape {rows.shape[1:]}, expected {destination.shape[1:]}.")
    destination[indices] = rows


def _decode_custom_info(custom: wire.BatchedCustomInfo, indices: np.ndarray, num_envs: int) -> CustomInfo:
    values: Dict[str, np.ndarray] = {}
    present: Dict[str, np.ndarray] = {}
    for section in _CUSTOM_INFO_SECTIONS:
        keys = [str(key) for key in getattr(custom, section.keys_field)]
        section_values, section_present = _decode_custom_section(custom, section, keys, indices, num_envs)
        for column, key in enumerate(keys):
            if key in values:
                raise RuntimeError(f"Custom info key '{key}' collides with an existing info field.")
            values[key] = section_values[:, column].copy()
            present[key] = section_present[:, column].copy()
    return CustomInfo(values=values, present=present)


def _decode_custom_section(
    custom: wire.BatchedCustomInfo,
    section: _CustomInfoSection,
    keys: Sequence[str],
    indices: np.ndarray,
    num_envs: int,
) -> Tuple[np.ndarray, np.ndarray]:
    values_payload = getattr(custom, section.values_field)
    present_payload = getattr(custom, section.present_field)
    num_rows = int(indices.size)
    num_keys = len(keys)
    values_per_key = int(np.prod(section.value_shape, dtype=np.int64)) if section.value_shape else 1

    full_values = np.zeros((num_envs, num_keys) + section.value_shape, dtype=section.dtype)
    full_present = np.zeros((num_envs, num_keys), dtype=np.bool_)

    if num_rows == 0:
        if num_keys != 0 or values_payload or present_payload:
            raise RuntimeError("custom has payload data but no indices.")
        return full_values, full_present

    if num_keys == 0:
        if values_payload or present_payload:
            raise RuntimeError("custom has payload data but no keys.")
        return full_values, full_present

    full_values[indices] = _decode_buffer(
        values_payload,
        section.wire_dtype,
        num_rows * num_keys * values_per_key,
        f"custom.{section.values_field}",
    ).reshape((num_rows, num_keys) + section.value_shape)
    full_present[indices] = _decode_buffer(
        present_payload,
        _BOOL,
        num_rows * num_keys,
        f"custom.{section.present_field}",
    ).reshape((num_rows, num_keys))
    return full_values, full_present
