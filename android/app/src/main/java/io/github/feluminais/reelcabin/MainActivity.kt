package io.github.feluminais.reelcabin

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.lifecycle.viewmodel.compose.viewModel
import io.github.feluminais.reelcabin.connect.ConnectViewModel
import io.github.feluminais.reelcabin.ui.ConnectScreen
import io.github.feluminais.reelcabin.ui.theme.ReelCabinTheme

public class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        val container = (application as ReelCabinApp).container
        setContent {
            ReelCabinTheme {
                val connect: ConnectViewModel = viewModel(factory = container.connectViewModels())
                ConnectScreen(connect)
            }
        }
    }
}
