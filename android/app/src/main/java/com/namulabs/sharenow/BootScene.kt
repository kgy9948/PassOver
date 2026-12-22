// ShareNow 부팅 애니메이션 장면 (NowKit/Boot/gen_boot.py 가 만든 파일. 고치려면 거기서)
package com.namulabs.sharenow

internal object BootScene {
    const val LIGHT = 0xFF38D1C4.toInt()
    const val DARK = 0xFF2563EB.toInt()
    const val MS = 980f
    val PARTS = arrayOf(
        "F|M31,44a5,5 0 1,0 10,0a5,5 0 1,0 -10,0z|p 36 44;s 70 280 0 1 b",
        "S|M45,44H72M64,36l8,8l-8,8|x 200 540 -46 0;a 200 320 0 1;x 640 720 0 4;x 720 860 0 -4 io",
        "S|M72,64H36M44,56l-8,8l8,8|x 330 670 46 0;a 330 450 0 1;x 720 800 0 -4;x 800 920 0 4 io",
        "W|660",
    )
}
