# Spring.cs and MathExtensions.cs (JLPM22/MotionMatching)

Critically damped springs for the hoverboard camera: `Scripts/Player/BoardCamera.cs` turns the camera's heading proxy
toward the board's heading with `Spring.SimpleSpringDamperImplicit` (a half-life, so it behaves the same at any frame
rate), and smooths the speed that pulls the camera back.

- Source: [JLPM22/MotionMatching](https://github.com/JLPM22/MotionMatching) at commit
  `35fc8ee9a0fd97f12de458ea81eaef7c8219d87a`: `com.jlpm.motionmatching/Runtime/Utils/Spring.cs` and
  `MathExtensions.cs`, copied unchanged
- They follow Daniel Holden's article "Spring-It-On: The Game Developer's Spring-Roll-Call",
  https://theorangeduck.com/page/spring-roll-call (credited at the top of Spring.cs)
- They use `Unity.Mathematics`, which is built into the editor
- License: MIT, Copyright (c) 2022-present Jose Luis Ponton, in `LICENSE.txt`
