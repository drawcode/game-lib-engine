using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DeviceUtil : GameObjectBehavior {
    private static DeviceUtil instance;

    private static DeviceUtil Instance {
        get {
            if (instance == null) {
                instance = UnityObjectUtil.FindObject<DeviceUtil>();
                if (instance == null) {
                    instance =
                        new GameObject("DeviceUtil", typeof(DeviceUtil))
                            .GetComponent<DeviceUtil>();
                }
            }
            return instance;
        }
    }

    void Start() {

    }

    public static void Vibrate() {
        // Haptics.Play applies the USE_GAME_LIB_GAMES vibrate setting itself.
        Engine.Utility.Haptics.Play(Engine.Utility.HapticKind.Heavy);
    }


}