from google.protobuf.internal import containers as _containers
from google.protobuf.internal import enum_type_wrapper as _enum_type_wrapper
from google.protobuf import descriptor as _descriptor
from google.protobuf import message as _message
from collections.abc import Iterable as _Iterable, Mapping as _Mapping
from typing import ClassVar as _ClassVar, Optional as _Optional, Union as _Union

DESCRIPTOR: _descriptor.FileDescriptor

class ProtocolVersion(int, metaclass=_enum_type_wrapper.EnumTypeWrapper):
    __slots__ = ()
    PROTOCOL_VERSION_UNSPECIFIED: _ClassVar[ProtocolVersion]
    PROTOCOL_VERSION_CURRENT: _ClassVar[ProtocolVersion]

class AutoResetMode(int, metaclass=_enum_type_wrapper.EnumTypeWrapper):
    __slots__ = ()
    AUTO_RESET_MODE_NEXT_STEP: _ClassVar[AutoResetMode]
    AUTO_RESET_MODE_SAME_STEP: _ClassVar[AutoResetMode]
    AUTO_RESET_MODE_DISABLED: _ClassVar[AutoResetMode]

class VisualObservationDataType(int, metaclass=_enum_type_wrapper.EnumTypeWrapper):
    __slots__ = ()
    VISUAL_OBSERVATION_DATA_TYPE_UINT8: _ClassVar[VisualObservationDataType]
    VISUAL_OBSERVATION_DATA_TYPE_FLOAT32: _ClassVar[VisualObservationDataType]
PROTOCOL_VERSION_UNSPECIFIED: ProtocolVersion
PROTOCOL_VERSION_CURRENT: ProtocolVersion
AUTO_RESET_MODE_NEXT_STEP: AutoResetMode
AUTO_RESET_MODE_SAME_STEP: AutoResetMode
AUTO_RESET_MODE_DISABLED: AutoResetMode
VISUAL_OBSERVATION_DATA_TYPE_UINT8: VisualObservationDataType
VISUAL_OBSERVATION_DATA_TYPE_FLOAT32: VisualObservationDataType

class InitializeRequest(_message.Message):
    __slots__ = ("protocol_version", "auto_reset_mode", "num_envs", "parameters", "scene_name", "reload_scene")
    PROTOCOL_VERSION_FIELD_NUMBER: _ClassVar[int]
    AUTO_RESET_MODE_FIELD_NUMBER: _ClassVar[int]
    NUM_ENVS_FIELD_NUMBER: _ClassVar[int]
    PARAMETERS_FIELD_NUMBER: _ClassVar[int]
    SCENE_NAME_FIELD_NUMBER: _ClassVar[int]
    RELOAD_SCENE_FIELD_NUMBER: _ClassVar[int]
    protocol_version: int
    auto_reset_mode: AutoResetMode
    num_envs: int
    parameters: _containers.RepeatedCompositeFieldContainer[EnvironmentParameter]
    scene_name: str
    reload_scene: bool
    def __init__(self, protocol_version: _Optional[int] = ..., auto_reset_mode: _Optional[_Union[AutoResetMode, str]] = ..., num_envs: _Optional[int] = ..., parameters: _Optional[_Iterable[_Union[EnvironmentParameter, _Mapping]]] = ..., scene_name: _Optional[str] = ..., reload_scene: bool = ...) -> None: ...

class InitializeResponse(_message.Message):
    __slots__ = ("protocol_version", "single_observation_space", "single_action_space", "num_envs", "single_visual_observation_space", "parameters")
    PROTOCOL_VERSION_FIELD_NUMBER: _ClassVar[int]
    SINGLE_OBSERVATION_SPACE_FIELD_NUMBER: _ClassVar[int]
    SINGLE_ACTION_SPACE_FIELD_NUMBER: _ClassVar[int]
    NUM_ENVS_FIELD_NUMBER: _ClassVar[int]
    SINGLE_VISUAL_OBSERVATION_SPACE_FIELD_NUMBER: _ClassVar[int]
    PARAMETERS_FIELD_NUMBER: _ClassVar[int]
    protocol_version: int
    single_observation_space: _containers.RepeatedCompositeFieldContainer[Space]
    single_action_space: _containers.RepeatedCompositeFieldContainer[Space]
    num_envs: int
    single_visual_observation_space: _containers.RepeatedCompositeFieldContainer[VisualObservationSpace]
    parameters: _containers.RepeatedCompositeFieldContainer[EnvironmentParameter]
    def __init__(self, protocol_version: _Optional[int] = ..., single_observation_space: _Optional[_Iterable[_Union[Space, _Mapping]]] = ..., single_action_space: _Optional[_Iterable[_Union[Space, _Mapping]]] = ..., num_envs: _Optional[int] = ..., single_visual_observation_space: _Optional[_Iterable[_Union[VisualObservationSpace, _Mapping]]] = ..., parameters: _Optional[_Iterable[_Union[EnvironmentParameter, _Mapping]]] = ...) -> None: ...

class EnvironmentParameter(_message.Message):
    __slots__ = ("key", "string_value", "float_value", "int_value")
    KEY_FIELD_NUMBER: _ClassVar[int]
    STRING_VALUE_FIELD_NUMBER: _ClassVar[int]
    FLOAT_VALUE_FIELD_NUMBER: _ClassVar[int]
    INT_VALUE_FIELD_NUMBER: _ClassVar[int]
    key: str
    string_value: str
    float_value: float
    int_value: int
    def __init__(self, key: _Optional[str] = ..., string_value: _Optional[str] = ..., float_value: _Optional[float] = ..., int_value: _Optional[int] = ...) -> None: ...

class Space(_message.Message):
    __slots__ = ("name", "continuous_size", "continuous_ranges", "discrete_sizes")
    NAME_FIELD_NUMBER: _ClassVar[int]
    CONTINUOUS_SIZE_FIELD_NUMBER: _ClassVar[int]
    CONTINUOUS_RANGES_FIELD_NUMBER: _ClassVar[int]
    DISCRETE_SIZES_FIELD_NUMBER: _ClassVar[int]
    name: str
    continuous_size: int
    continuous_ranges: _containers.RepeatedCompositeFieldContainer[MinMax]
    discrete_sizes: _containers.RepeatedScalarFieldContainer[int]
    def __init__(self, name: _Optional[str] = ..., continuous_size: _Optional[int] = ..., continuous_ranges: _Optional[_Iterable[_Union[MinMax, _Mapping]]] = ..., discrete_sizes: _Optional[_Iterable[int]] = ...) -> None: ...

class MinMax(_message.Message):
    __slots__ = ("index", "min_value", "max_value")
    INDEX_FIELD_NUMBER: _ClassVar[int]
    MIN_VALUE_FIELD_NUMBER: _ClassVar[int]
    MAX_VALUE_FIELD_NUMBER: _ClassVar[int]
    index: int
    min_value: float
    max_value: float
    def __init__(self, index: _Optional[int] = ..., min_value: _Optional[float] = ..., max_value: _Optional[float] = ...) -> None: ...

class ResetRequest(_message.Message):
    __slots__ = ("envs_to_reset", "reload_scene")
    ENVS_TO_RESET_FIELD_NUMBER: _ClassVar[int]
    RELOAD_SCENE_FIELD_NUMBER: _ClassVar[int]
    envs_to_reset: _containers.RepeatedCompositeFieldContainer[ResetParameters]
    reload_scene: bool
    def __init__(self, envs_to_reset: _Optional[_Iterable[_Union[ResetParameters, _Mapping]]] = ..., reload_scene: bool = ...) -> None: ...

class ResetParameters(_message.Message):
    __slots__ = ("index", "continuous", "seed")
    INDEX_FIELD_NUMBER: _ClassVar[int]
    CONTINUOUS_FIELD_NUMBER: _ClassVar[int]
    SEED_FIELD_NUMBER: _ClassVar[int]
    index: int
    continuous: _containers.RepeatedScalarFieldContainer[float]
    seed: int
    def __init__(self, index: _Optional[int] = ..., continuous: _Optional[_Iterable[float]] = ..., seed: _Optional[int] = ...) -> None: ...

class StepRequest(_message.Message):
    __slots__ = ("actions", "physics_steps", "time_scale", "apply_action_every_physics_step", "ui_strings")
    ACTIONS_FIELD_NUMBER: _ClassVar[int]
    PHYSICS_STEPS_FIELD_NUMBER: _ClassVar[int]
    TIME_SCALE_FIELD_NUMBER: _ClassVar[int]
    APPLY_ACTION_EVERY_PHYSICS_STEP_FIELD_NUMBER: _ClassVar[int]
    UI_STRINGS_FIELD_NUMBER: _ClassVar[int]
    actions: _containers.RepeatedCompositeFieldContainer[Action]
    physics_steps: int
    time_scale: float
    apply_action_every_physics_step: bool
    ui_strings: _containers.RepeatedScalarFieldContainer[str]
    def __init__(self, actions: _Optional[_Iterable[_Union[Action, _Mapping]]] = ..., physics_steps: _Optional[int] = ..., time_scale: _Optional[float] = ..., apply_action_every_physics_step: bool = ..., ui_strings: _Optional[_Iterable[str]] = ...) -> None: ...

class Action(_message.Message):
    __slots__ = ("continuous", "discrete")
    CONTINUOUS_FIELD_NUMBER: _ClassVar[int]
    DISCRETE_FIELD_NUMBER: _ClassVar[int]
    continuous: _containers.RepeatedScalarFieldContainer[float]
    discrete: _containers.RepeatedScalarFieldContainer[int]
    def __init__(self, continuous: _Optional[_Iterable[float]] = ..., discrete: _Optional[_Iterable[int]] = ...) -> None: ...

class VisualObservationSpace(_message.Message):
    __slots__ = ("name", "shape", "data_type", "low", "high")
    NAME_FIELD_NUMBER: _ClassVar[int]
    SHAPE_FIELD_NUMBER: _ClassVar[int]
    DATA_TYPE_FIELD_NUMBER: _ClassVar[int]
    LOW_FIELD_NUMBER: _ClassVar[int]
    HIGH_FIELD_NUMBER: _ClassVar[int]
    name: str
    shape: _containers.RepeatedScalarFieldContainer[int]
    data_type: VisualObservationDataType
    low: float
    high: float
    def __init__(self, name: _Optional[str] = ..., shape: _Optional[_Iterable[int]] = ..., data_type: _Optional[_Union[VisualObservationDataType, str]] = ..., low: _Optional[float] = ..., high: _Optional[float] = ...) -> None: ...

class BatchedVisualObservation(_message.Message):
    __slots__ = ("name", "data")
    NAME_FIELD_NUMBER: _ClassVar[int]
    DATA_FIELD_NUMBER: _ClassVar[int]
    name: str
    data: bytes
    def __init__(self, name: _Optional[str] = ..., data: _Optional[bytes] = ...) -> None: ...

class BatchedObservation(_message.Message):
    __slots__ = ("num_envs", "continuous_size", "discrete_size", "continuous_f32", "discrete_i32", "visual")
    NUM_ENVS_FIELD_NUMBER: _ClassVar[int]
    CONTINUOUS_SIZE_FIELD_NUMBER: _ClassVar[int]
    DISCRETE_SIZE_FIELD_NUMBER: _ClassVar[int]
    CONTINUOUS_F32_FIELD_NUMBER: _ClassVar[int]
    DISCRETE_I32_FIELD_NUMBER: _ClassVar[int]
    VISUAL_FIELD_NUMBER: _ClassVar[int]
    num_envs: int
    continuous_size: int
    discrete_size: int
    continuous_f32: bytes
    discrete_i32: bytes
    visual: _containers.RepeatedCompositeFieldContainer[BatchedVisualObservation]
    def __init__(self, num_envs: _Optional[int] = ..., continuous_size: _Optional[int] = ..., discrete_size: _Optional[int] = ..., continuous_f32: _Optional[bytes] = ..., discrete_i32: _Optional[bytes] = ..., visual: _Optional[_Iterable[_Union[BatchedVisualObservation, _Mapping]]] = ...) -> None: ...

class BatchedCustomInfo(_message.Message):
    __slots__ = ("keys", "values_f32", "present", "keys_i32", "values_i32", "present_i32", "keys_bool", "values_bool", "present_bool", "keys_vector3", "values_vector3_f32", "present_vector3", "keys_quaternion", "values_quaternion_f32", "present_quaternion")
    KEYS_FIELD_NUMBER: _ClassVar[int]
    VALUES_F32_FIELD_NUMBER: _ClassVar[int]
    PRESENT_FIELD_NUMBER: _ClassVar[int]
    KEYS_I32_FIELD_NUMBER: _ClassVar[int]
    VALUES_I32_FIELD_NUMBER: _ClassVar[int]
    PRESENT_I32_FIELD_NUMBER: _ClassVar[int]
    KEYS_BOOL_FIELD_NUMBER: _ClassVar[int]
    VALUES_BOOL_FIELD_NUMBER: _ClassVar[int]
    PRESENT_BOOL_FIELD_NUMBER: _ClassVar[int]
    KEYS_VECTOR3_FIELD_NUMBER: _ClassVar[int]
    VALUES_VECTOR3_F32_FIELD_NUMBER: _ClassVar[int]
    PRESENT_VECTOR3_FIELD_NUMBER: _ClassVar[int]
    KEYS_QUATERNION_FIELD_NUMBER: _ClassVar[int]
    VALUES_QUATERNION_F32_FIELD_NUMBER: _ClassVar[int]
    PRESENT_QUATERNION_FIELD_NUMBER: _ClassVar[int]
    keys: _containers.RepeatedScalarFieldContainer[str]
    values_f32: bytes
    present: bytes
    keys_i32: _containers.RepeatedScalarFieldContainer[str]
    values_i32: bytes
    present_i32: bytes
    keys_bool: _containers.RepeatedScalarFieldContainer[str]
    values_bool: bytes
    present_bool: bytes
    keys_vector3: _containers.RepeatedScalarFieldContainer[str]
    values_vector3_f32: bytes
    present_vector3: bytes
    keys_quaternion: _containers.RepeatedScalarFieldContainer[str]
    values_quaternion_f32: bytes
    present_quaternion: bytes
    def __init__(self, keys: _Optional[_Iterable[str]] = ..., values_f32: _Optional[bytes] = ..., present: _Optional[bytes] = ..., keys_i32: _Optional[_Iterable[str]] = ..., values_i32: _Optional[bytes] = ..., present_i32: _Optional[bytes] = ..., keys_bool: _Optional[_Iterable[str]] = ..., values_bool: _Optional[bytes] = ..., present_bool: _Optional[bytes] = ..., keys_vector3: _Optional[_Iterable[str]] = ..., values_vector3_f32: _Optional[bytes] = ..., present_vector3: _Optional[bytes] = ..., keys_quaternion: _Optional[_Iterable[str]] = ..., values_quaternion_f32: _Optional[bytes] = ..., present_quaternion: _Optional[bytes] = ...) -> None: ...

class BatchedFinalInfo(_message.Message):
    __slots__ = ("final_observation",)
    FINAL_OBSERVATION_FIELD_NUMBER: _ClassVar[int]
    final_observation: BatchedObservation
    def __init__(self, final_observation: _Optional[_Union[BatchedObservation, _Mapping]] = ...) -> None: ...

class ResetResponse(_message.Message):
    __slots__ = ("observation", "custom_indices_i32", "custom")
    OBSERVATION_FIELD_NUMBER: _ClassVar[int]
    CUSTOM_INDICES_I32_FIELD_NUMBER: _ClassVar[int]
    CUSTOM_FIELD_NUMBER: _ClassVar[int]
    observation: BatchedObservation
    custom_indices_i32: bytes
    custom: BatchedCustomInfo
    def __init__(self, observation: _Optional[_Union[BatchedObservation, _Mapping]] = ..., custom_indices_i32: _Optional[bytes] = ..., custom: _Optional[_Union[BatchedCustomInfo, _Mapping]] = ...) -> None: ...

class StepResponse(_message.Message):
    __slots__ = ("observation", "rewards_f32", "dones", "truncates", "custom_indices_i32", "custom", "final_indices_i32", "final_info")
    OBSERVATION_FIELD_NUMBER: _ClassVar[int]
    REWARDS_F32_FIELD_NUMBER: _ClassVar[int]
    DONES_FIELD_NUMBER: _ClassVar[int]
    TRUNCATES_FIELD_NUMBER: _ClassVar[int]
    CUSTOM_INDICES_I32_FIELD_NUMBER: _ClassVar[int]
    CUSTOM_FIELD_NUMBER: _ClassVar[int]
    FINAL_INDICES_I32_FIELD_NUMBER: _ClassVar[int]
    FINAL_INFO_FIELD_NUMBER: _ClassVar[int]
    observation: BatchedObservation
    rewards_f32: bytes
    dones: bytes
    truncates: bytes
    custom_indices_i32: bytes
    custom: BatchedCustomInfo
    final_indices_i32: bytes
    final_info: BatchedFinalInfo
    def __init__(self, observation: _Optional[_Union[BatchedObservation, _Mapping]] = ..., rewards_f32: _Optional[bytes] = ..., dones: _Optional[bytes] = ..., truncates: _Optional[bytes] = ..., custom_indices_i32: _Optional[bytes] = ..., custom: _Optional[_Union[BatchedCustomInfo, _Mapping]] = ..., final_indices_i32: _Optional[bytes] = ..., final_info: _Optional[_Union[BatchedFinalInfo, _Mapping]] = ...) -> None: ...
