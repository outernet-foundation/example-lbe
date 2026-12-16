using Nessle;
using UnityEngine;

using static Nessle.UIBuilder;
using static Nessle.Props;
using System;
using ObserveThing;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Outernet.ExampleLBE
{
    public enum ConnectionStatus
    {
        Disconnected,
        Connecting,
        Connected
    }

    public static class ExampleUI
    {
        public struct MainUIProps
        {
            public IValueObservable<bool> menuOpen;
            public Action onMenuOpenToggled;

            public IValueObservable<string> username;
            public IValueObservable<string> password;
            public IValueObservable<LoginStatus> logInStatus;
            public IValueObservable<string> loginError;
            public Action<string, string> onLoginSelected;
            public Action onLogOutSelected;

            public IValueObservable<string> nickname;
            public IListObservable<TypedDropdownElementProps<Color>> playerColors;
            public IValueObservable<Color> playerColor;
            public IValueObservable<string> roomName;
            public Action<string, string, Color> onJoinRoomSelected;

            public IValueObservable<ConnectionStatus> roomConnectionStatus;

            public Action onLeaveRoomSelected;
        }

        public static IControl MainUI(MainUIProps props = default, ElementProps element = default, LayoutProps layout = default)
        {
            return Canvas(
                element: element,
                layout: layout,
                props: new()
                {
                    children = List(
                        Control(
                            element: new() { active = props.menuOpen },
                            layout: FillParentProps(),
                            children: List(
                                Value(Image(
                                    layout: FillParentProps(),
                                    props: new() { style = { color = Value(new Color(0.17f, 0.17f, 0.17f, 1f)) } }
                                )),
                                Operators.ObservableCombineValues(
                                    props.logInStatus,
                                    props.roomConnectionStatus,
                                    (logInStatus, connectionStatus) =>
                                    {
                                        if (logInStatus != LoginStatus.LoggedIn)
                                        {
                                            return LoginUI(
                                                layout: FillParentProps(),
                                                props: new()
                                                {
                                                    username = props.username,
                                                    password = props.password,
                                                    logInStatus = props.logInStatus,
                                                    loginError = props.loginError,
                                                    onLoginSelected = props.onLoginSelected
                                                }
                                            );
                                        }

                                        switch (connectionStatus)
                                        {
                                            case ConnectionStatus.Disconnected:
                                                return JoinRoomUI(
                                                    layout: FillParentProps(),
                                                    props: new()
                                                    {
                                                        roomName = props.roomName,
                                                        playerName = props.nickname,
                                                        playerColor = props.playerColor,
                                                        playerColors = props.playerColors,
                                                        onJoinRoomSelected = props.onJoinRoomSelected,
                                                        onLogOutSelected = props.onLogOutSelected
                                                    }
                                                );

                                            case ConnectionStatus.Connecting:
                                                return JoiningRoomUI(
                                                    layout: FillParentProps(),
                                                    props: new() { roomName = props.roomName }
                                                );

                                            case ConnectionStatus.Connected:
                                                return InRoomUI(
                                                    layout: FillParentProps(),
                                                    props: new()
                                                    {
                                                        roomName = props.roomName,
                                                        onLeaveSelected = () => props.onLeaveRoomSelected?.Invoke()
                                                    }
                                                );

                                            default:
                                                throw new Exception($"Unhandled connection status {connectionStatus}");
                                        }
                                    }
                                )
                                .ObservableCreate(x => x) // do this so the menus will be destroyed when we navigate away
                            )
                        ),
                        Button(
                            element: new()
                            {
                                active = Operators.ObservableCombineValues(
                                    props.logInStatus,
                                    props.roomConnectionStatus,
                                    (loginStatus, roomConnectionStatus) => loginStatus == LoginStatus.LoggedIn && roomConnectionStatus == ConnectionStatus.Connected
                                )
                            },
                            layout: new()
                            {
                                pivot = Value(Vector2.one),
                                anchorMin = Value(Vector2.one),
                                anchorMax = Value(Vector2.one),
                                anchoredPosition = Value(new Vector2(-20, -20)),
                                fitContentHorizontal = Value(UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize)
                            },
                            props: new()
                            {
                                onClick = () => props.onMenuOpenToggled?.Invoke(),
                                content = List(
                                    Text(new()
                                    {
                                        value = Value("Menu")
                                    })
                                )
                            }
                        )
                    )
                }
            );
        }

        public static IControl WorldspaceCanvas(CanvasProps props = default, ElementProps element = default, LayoutProps layout = default)
        {
            props.worldCamera = props.worldCamera ?? Value(Camera.main);
            props.renderMode = props.renderMode ?? Value(RenderMode.WorldSpace);
            layout.localScale = layout.localScale ?? Value(new Vector3(0.001f, 0.001f, 0.001f));
            layout.sizeDelta = layout.sizeDelta ?? Value(new Vector2(720, 405));

            var control = Canvas(props, element, layout);

            control.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();

            return control;
        }

        public struct LoginUIProps
        {
            public IValueObservable<string> username;
            public IValueObservable<string> password;
            public IValueObservable<LoginStatus> logInStatus;
            public IValueObservable<string> loginError;
            public Action<string, string> onLoginSelected;
        }

        public static IControl LoginUI(LoginUIProps props = default, LayoutProps layout = default, ElementProps element = default)
        {
            var usernameInternal = new ObservableValue<string>();
            var passwordInternal = new ObservableValue<string>();
            var canLogIn = props.logInStatus.ObservableSelect(x => x == LoginStatus.NotLoggedIn || x == LoginStatus.Error);

            element.bindings.Add(
                props.username?.Subscribe(x => usernameInternal.value = x),
                props.password?.Subscribe(x => passwordInternal.value = x)
            );

            return VerticalLayout(
                layout: layout,
                element: element,
                props: new()
                {
                    childAlignment = Value(TextAnchor.MiddleCenter),
                    childControlWidth = Value(true),
                    childControlHeight = Value(true),
                    children = List(VerticalLayout(
                        layout: new()
                        {
                            flexibleWidth = Value(0f),
                            preferredWidth = Value(310f)
                        },
                        props: new()
                        {
                            childAlignment = Value(TextAnchor.MiddleCenter),
                            childControlWidth = Value(true),
                            childControlHeight = Value(true),
                            children = List(
                                LabeledProperty(new()
                                {
                                    label = Value("User"),
                                    property = InputField(
                                        layout: new()
                                        {
                                            preferredWidth = Value(200f),
                                            flexibleWidth = Value(1f)
                                        },
                                        props: new()
                                        {
                                            value = usernameInternal,
                                            interactable = canLogIn,
                                            onValueChanged = x => usernameInternal.value = x
                                        }
                                    )
                                }),
                                LabeledProperty(new()
                                {
                                    label = Value("Password"),
                                    property = InputField(
                                        layout: new()
                                        {
                                            preferredWidth = Value(200f),
                                            flexibleWidth = Value(1f)
                                        },
                                        props: new()
                                        {
                                            contentType = Value(TMPro.TMP_InputField.ContentType.Password),
                                            interactable = canLogIn,
                                            value = passwordInternal,
                                            onValueChanged = x => passwordInternal.value = x
                                        }
                                    )
                                }),
                                VerticalLayout(
                                    element: new() { active = props.loginError?.ObservableSelect(x => !string.IsNullOrEmpty(x)) },
                                    layout: new() { flexibleWidth = Value(0f) },
                                    props: new()
                                    {
                                        childControlWidth = Value(true),
                                        childControlHeight = Value(true),
                                        children = List(
                                            Text(
                                                layout: new() { flexibleWidth = Value(1f) },
                                                props: new()
                                                {
                                                    value = props.loginError?.ObservableSelect(x => $"Error: {x}"),
                                                    style = new()
                                                    {
                                                        color = Value(Color.red),
                                                        textWrappingMode = Value(TMPro.TextWrappingModes.Normal)
                                                    }
                                                }
                                            )
                                        )
                                    }
                                ),
                                Button(
                                    layout: new() { flexibleWidth = Value(1f) },
                                    props: new()
                                    {
                                        interactable = canLogIn,
                                        content = List(Text(new() { value = Value("Log In") })),
                                        onClick = () => props.onLoginSelected?.Invoke(usernameInternal.value, passwordInternal.value)
                                    }
                                )
                            )
                        }
                    ))
                }
            );
        }

        public struct JoinRoomUIProps
        {
            public IValueObservable<string> roomName;
            public IValueObservable<string> playerName;
            public IValueObservable<Color> playerColor;
            public IListObservable<TypedDropdownElementProps<Color>> playerColors;
            public Action<string, string, Color> onJoinRoomSelected;
            public Action onLogOutSelected;
        }

        public static IControl JoinRoomUI(JoinRoomUIProps props = default, LayoutProps layout = default, ElementProps element = default)
        {
            var roomNameInternal = new ObservableValue<string>();
            var playerNameInternal = new ObservableValue<string>();
            var playerColorInternal = new ObservableValue<Color>();

            element.bindings.Add(
                props.roomName?.Subscribe(x => roomNameInternal.value = x),
                props.playerName?.Subscribe(x => playerNameInternal.value = x),
                props.playerColor?.Subscribe(x => playerColorInternal.value = x)
            );

            return Control(
                element: element,
                layout: layout,
                children: List(
                    VerticalLayout(
                        layout: FillParentProps(),
                        props: new()
                        {
                            childAlignment = Value(TextAnchor.MiddleCenter),
                            childControlWidth = Value(true),
                            childControlHeight = Value(true),
                            children = List(VerticalLayout(
                                layout: new()
                                {
                                    flexibleWidth = Value(0f),
                                },
                                props: new()
                                {
                                    childAlignment = Value(TextAnchor.UpperLeft),
                                    childControlWidth = Value(true),
                                    childControlHeight = Value(true),
                                    children = List(
                                        LabeledProperty(new()
                                        {
                                            label = Value("Room Name"),
                                            property = InputField(
                                                layout: new()
                                                {
                                                    preferredWidth = Value(200f),
                                                    flexibleWidth = Value(1f)
                                                },
                                                props: new()
                                                {
                                                    value = roomNameInternal,
                                                    onValueChanged = x => roomNameInternal.value = x
                                                }
                                            )
                                        }),
                                        LabeledProperty(new()
                                        {
                                            label = Value("Nickname"),
                                            property = InputField(
                                                layout: new()
                                                {
                                                    preferredWidth = Value(200f),
                                                    flexibleWidth = Value(1f)
                                                },
                                                props: new()
                                                {
                                                    value = playerNameInternal,
                                                    onValueChanged = x => playerNameInternal.value = x
                                                }
                                            )
                                        }),
                                        LabeledProperty(new()
                                        {
                                            label = Value("Color"),
                                            property = TypedDropdown<Color>(
                                                layout: new()
                                                {
                                                    preferredWidth = Value(200f),
                                                    flexibleWidth = Value(1f)
                                                },
                                                props: new()
                                                {
                                                    value = playerColorInternal,
                                                    options = props.playerColors,
                                                    onValueChanged = x => playerColorInternal.value = x
                                                }
                                            )
                                        }),
                                        Button(
                                            layout: new() { flexibleWidth = Value(1f) },
                                            props: new()
                                            {
                                                content = List(Text(new() { value = Value("Join") })),
                                                onClick = () => props.onJoinRoomSelected?.Invoke(roomNameInternal.value, playerNameInternal.value, playerColorInternal.value)
                                            }
                                        )
                                    )
                                }
                            ))
                        }
                    ),
                    Button(
                        layout: new()
                        {
                            pivot = Value(Vector2.one),
                            anchorMin = Value(Vector2.one),
                            anchorMax = Value(Vector2.one),
                            anchoredPosition = Value(new Vector2(-20, -20)),
                            fitContentHorizontal = Value(UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize),
                        },
                        props: new()
                        {
                            onClick = () => props.onLogOutSelected?.Invoke(),
                            background = new() { style = new() { color = Value(new Color(0.33f, 0, 0, 1)) } },
                            content = List(
                                Text(new()
                                {
                                    value = Value("Log Out"),
                                    style = new()
                                    {
                                        color = Value(Color.red),
                                        margin = Value(new Vector4(5, 0, 5, 0))
                                    }
                                })
                            )
                        }
                    )
                )
            );
        }

        public struct InRoomUIProps
        {
            public IValueObservable<string> roomName;
            public Action onLeaveSelected;
        }

        public static IControl InRoomUI(InRoomUIProps props = default, LayoutProps layout = default, ElementProps element = default)
        {
            return VerticalLayout(
                element: element,
                layout: layout,
                props: new()
                {
                    childAlignment = Value(TextAnchor.MiddleCenter),
                    childControlWidth = Value(true),
                    childControlHeight = Value(true),
                    spacing = Value(20f),
                    children = List(
                        Text(new()
                        {
                            value = props.roomName?.ObservableSelect(x => $"In Room {x}"),
                            style = new()
                            {
                                verticalAlignment = Value(TMPro.VerticalAlignmentOptions.Capline),
                                horizontalAlignment = Value(TMPro.HorizontalAlignmentOptions.Center)
                            }
                        }),
                        Text(new()
                        {
                            value = props.roomName?.ObservableSelect(x => "Use the menu button to toggle this menu"),
                            style = new()
                            {
                                verticalAlignment = Value(TMPro.VerticalAlignmentOptions.Capline),
                                horizontalAlignment = Value(TMPro.HorizontalAlignmentOptions.Center)
                            }
                        }),
                        Button(new()
                        {
                            background = new() { style = new() { color = Value(new Color(0.33f, 0, 0, 1f)) } },
                            onClick = () => props.onLeaveSelected?.Invoke(),
                            content = List(
                                Text(
                                    layout: new()
                                    {
                                        preferredWidth = Value(200f)
                                    },
                                    props: new()
                                    {
                                        value = Value("Leave Room"),
                                        style = new()
                                        {
                                            color = Value(Color.red),
                                            horizontalAlignment = Value(TMPro.HorizontalAlignmentOptions.Center),
                                            verticalAlignment = Value(TMPro.VerticalAlignmentOptions.Capline)
                                        }
                                    }
                                )
                            )
                        })
                    )
                }
            );
        }

        public struct JoiningRoomUIProps
        {
            public IValueObservable<string> roomName;
        }

        public static IControl JoiningRoomUI(JoiningRoomUIProps props = default, LayoutProps layout = default, ElementProps element = default)
        {
            return Text(
                element: element,
                layout: layout,
                props: new()
                {
                    value = props.roomName.ObservableSelect(x => $"Joining {x}..."),
                    style = new()
                    {
                        verticalAlignment = Value(TMPro.VerticalAlignmentOptions.Capline),
                        horizontalAlignment = Value(TMPro.HorizontalAlignmentOptions.Center)
                    }
                }
            );
        }

        public struct LabeledPropertyProps
        {
            public IValueObservable<float> spacing;
            public IValueObservable<float> labelWidth;
            public IValueObservable<string> label;
            public TextStyleProps labelStyle;
            public IControl property;
        }

        public static IControl LabeledProperty(LabeledPropertyProps props = default, ElementProps element = default, LayoutProps layout = default)
        {
            props.spacing = props.spacing ?? Value(10f);
            props.labelWidth = props.labelWidth ?? Value(100f);

            return HorizontalLayout(
                element: element,
                layout: layout,
                props: new()
                {
                    childControlHeight = Value(true),
                    childControlWidth = Value(true),
                    childAlignment = Value(TextAnchor.MiddleLeft),
                    children = List(
                        Text(
                            props: new() { value = props.label, style = props.labelStyle },
                            layout: new()
                            {
                                preferredWidth = props.labelWidth,
                                minWidth = props.labelWidth
                            }
                        ),
                        props.property
                    )
                }
            );
        }

        public static LayoutProps FillParentProps()
        {
            return new()
            {
                anchorMin = Value(Vector2.zero),
                anchorMax = Value(Vector2.one),
                offsetMin = Value(Vector2.zero),
                offsetMax = Value(Vector2.zero)
            };
        }

        public struct TypedDropdownProps<T>
        {
            public IValueObservable<T> value;
            public IValueObservable<bool> allowMultiselect;
            public IListObservable<TypedDropdownElementProps<T>> options;
            public IValueObservable<bool> interactable;

            public TextStyleProps captionTextStyle;
            public TextStyleProps itemTextStyle;

            public Action<T> onValueChanged;
        }

        public struct TypedDropdownElementProps<T>
        {
            public IValueObservable<string> label;
            public T value;
        }

        public static IControl TypedDropdown<T>(TypedDropdownProps<T> props = default, LayoutProps layout = default, ElementProps element = default)
        {
            var optionsInternal = new ObservableList<TypedDropdownElementProps<T>>();
            var valueInternal = new ObservableValue<T>();

            element.bindings.Add(
                props.options?.Subscribe(
                    onAdd: (index, element) => optionsInternal.Insert(index, element),
                    onRemove: (index, element) => optionsInternal.RemoveAt(index)
                ),
                props.value?.Subscribe(x => valueInternal.value = x),
                valueInternal.Subscribe(x => props.onValueChanged?.Invoke(x))
            );

            return Dropdown(
                element: element,
                layout: layout,
                props: new()
                {
                    value = optionsInternal.ObservableSelect(x => x.value).ObservableIndexOf(valueInternal).ObservableSelect(x => x.found ? x.index : -1),
                    allowMultiselect = props.allowMultiselect,
                    options = optionsInternal.ObservableSelect(x => x.label),
                    interactable = props.interactable,
                    captionTextStyle = props.captionTextStyle,
                    itemTextStyle = props.itemTextStyle,
                    onValueChanged = index => valueInternal.value = index == -1 ? default : optionsInternal[index].value
                }
            );
        }
    }
}