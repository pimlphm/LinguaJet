# 学术译文对读 · Academic translation review

20 句原创测试材料，数值和引文编号为示例。两组均使用 linguajet-hymt:1.8b，使用相同的中文原句和本地术语提示。<br>
Twenty original test sentences with illustrative values and citations. Both paths receive the same source and local terminology hints.

| 路径 / Path | 完成 / Complete | 时间 / ms | Tokens | 检查 / Checks passed |
|---|---:|---:|---:|---:|
| 并行 / Batch | 20/20 | 5801 | 462 | 76/76 |
| 串行 / Serial | 20/20 | 8226 | 463 | 76/76 |

串行通过而并行未通过 0 项，反向 0 项。每条按并行 / 串行列出。<br>
Serial-only passes 0, batch-only passes 0. Each mark pair is batch / serial.

先并行，释放进程后逐句串行。时间含各自的启动开销，未使用译文缓存。规则检查数值、术语、限定语等线索，可能误判同义表达或漏掉语义错误，请对照译文复核。<br>
Batch ran first and was released before serial translation. Times include any startup costs, with no translation cache hits. Rule checks cover selected signals. They can flag synonyms or miss meaning errors and do not measure overall accuracy.

## 先看术语 · Terminology first

第一轮中，“空白对照组”在并行译文里只剩下 “control group”。常规规则仍全部通过。逐句复核后，工作台为匹配到的中英术语附加提示。下面的 20 句复测中，第 3、15、16、18 句参与过术语调试。参考译文没有发给模型。<br>
The first batch run dropped “blank” from “blank control group” even though all original checks passed. We added terminology hints after inspecting the translations. Cases 3, 15, 16 and 18 informed that change. Neither path received reference sentences.

| 原文 · Source | 最初的并行译文片段 · Initial batch | 复测片段 · Retest |
| --- | --- | --- |
| 欧姆电阻 | Ohm’s resistance | ohmic resistors |
| 组内相关性 | group-related dependencies | within-group correlations |
| 归一化参数 | normalized parameters | normalization parameters |
| 空白对照组 | control group | blank control group |

复测中，18 句的并行和串行译文逐字相同。第 9 句的表达和第 13 句的时态有所不同。第 13 句仍需结合论文全文统一时态。<br>
The two paths produced identical text for 18 of 20 sentences. Wording differs in case 9 and tense differs in case 13. Review tense in the context of the paper.

## 逐句复测 · Sentence-by-sentence retest

### 1 · 在稳态条件下，接触热阻可能导致界面两侧出现温差 [2]。

* 参考 / Reference · Under steady-state conditions, thermal contact resistance may cause a temperature difference across the interface [2].
* 并行 / Batch · Under steady-state conditions, contact thermal resistance may lead to a temperature difference across the interface [2].
* 串行 / Serial (2653 ms) · Under steady-state conditions, contact thermal resistance may lead to a temperature difference across the interface [2].
* 数值与标记 / values ✓/✓ · 热阻 / resistance ✓/✓ · 稳态 / steady state ✓/✓ · 可能 / hedge ✓/✓

### 2 · 载荷从 30 N 增至 48 N 时，悬臂梁的挠度随之增大。

* 参考 / Reference · The deflection of the cantilever beam increased as the load rose from 30 N to 48 N.
* 并行 / Batch · When the load increases from 30 N to 48 N, the deflection of the cantilever beam also increases.
* 串行 / Serial (303 ms) · When the load increases from 30 N to 48 N, the deflection of the cantilever beam also increases.
* 数值与标记 / values ✓/✓ · 悬臂梁 / cantilever ✓/✓ · 挠度 / deflection ✓/✓ · 递增 / increase ✓/✓ · 顺序 / direction ✓/✓

### 3 · 对于欧姆电阻，电压与电流满足 V = IR，其中 R 为电阻值。

* 参考 / Reference · For an ohmic resistor, voltage and current obey V = IR, where R is the resistance.
* 并行 / Batch · For ohmic resistors, the relationship between voltage and current is given by V = IR, where R represents the resistance value.
* 串行 / Serial (340 ms) · For ohmic resistors, the relationship between voltage and current is given by V = IR, where R represents the resistance value.
* 电压 / voltage ✓/✓ · 电流 / current ✓/✓ · 公式 / equation ✓/✓

### 4 · 在 12.5 kHz 的采样频率下，滤波器未能完全消除混叠。

* 参考 / Reference · At a sampling frequency of 12.5 kHz, the filter failed to eliminate aliasing completely.
* 并行 / Batch · At a sampling frequency of 12.5 kHz, the filter was unable to completely eliminate aliasing.
* 串行 / Serial (275 ms) · At a sampling frequency of 12.5 kHz, the filter was unable to completely eliminate aliasing.
* 数值与标记 / values ✓/✓ · 采样 / sampling ✓/✓ · 混叠 / aliasing ✓/✓ · 未能 / negation ✓/✓

### 5 · 校准后，传感器的响应时间由 8.0 ms 缩短至 5.2 ms。

* 参考 / Reference · After calibration, the sensor response time fell from 8.0 ms to 5.2 ms.
* 并行 / Batch · After calibration, the response time of the sensor has been reduced from 8.0 ms to 5.2 ms.
* 串行 / Serial (318 ms) · After calibration, the response time of the sensor has been reduced from 8.0 ms to 5.2 ms.
* 数值与标记 / values ✓/✓ · 校准 / calibration ✓/✓ · 响应 / response ✓/✓ · 缩短 / decrease ✓/✓ · 顺序 / direction ✓/✓

### 6 · 退火温度为 650 &#176;C 时，合金的平均晶粒尺寸增大了 14%。

* 参考 / Reference · At an annealing temperature of 650 &#176;C, the mean grain size of the alloy increased by 14%.
* 并行 / Batch · When the annealing temperature was 650 &#176;C, the average grain size of the alloy increased by 14%.
* 串行 / Serial (295 ms) · When the annealing temperature was 650 &#176;C, the average grain size of the alloy increased by 14%.
* 数值与标记 / values ✓/✓ · 退火 / annealing ✓/✓ · 晶粒 / grains ✓/✓ · 增大 / increase ✓/✓

### 7 · 显微镜下未发现裂纹，但仍无法排除亚表面损伤的可能性。

* 参考 / Reference · No cracks were observed under the microscope, but subsurface damage cannot be ruled out.
* 并行 / Batch · No cracks were found under the microscope, but the possibility of sub-surface damage cannot be ruled out.
* 串行 / Serial (264 ms) · No cracks were found under the microscope, but the possibility of sub-surface damage cannot be ruled out.
* 未发现 / no cracks ✓/✓ · 亚表面 / subsurface ✓/✓ · 无法排除 / not excluded ✓/✓

### 8 · 依据文献 [7] 的方法测得涂层的拉伸强度为 32.6 MPa。

* 参考 / Reference · The tensile strength of the coating was measured as 32.6 MPa using the method in [7].
* 并行 / Batch · According to the method described in literature [7], the tensile strength of the coating was measured to be 32.6 MPa.
* 串行 / Serial (336 ms) · According to the method described in literature [7], the tensile strength of the coating was measured to be 32.6 MPa.
* 数值与标记 / values ✓/✓ · 拉伸强度 / tensile strength ✓/✓ · 涂层 / coating ✓/✓

### 9 · 孔隙率降低并不意味着材料的断裂韧性一定提高。

* 参考 / Reference · A decrease in porosity does not necessarily imply an increase in the fracture toughness of the material.
* 并行 / Batch · A decrease in porosity does not necessarily mean that the material&#39;s fracture toughness improves.
* 串行 / Serial (233 ms) · A decrease in porosity does not necessarily mean an increase in the material&#39;s fracture toughness.
* 孔隙率 / porosity ✓/✓ · 断裂韧性 / fracture toughness ✓/✓ · 非必然 / qualification ✓/✓

### 10 · 仅在温差小于 15 K 时，才可忽略热膨胀对测量结果的影响。

* 参考 / Reference · The effect of thermal expansion on the measurements can be neglected only when the temperature difference is below 15 K.
* 并行 / Batch · The effect of thermal expansion can be ignored only when the temperature difference is less than 15 K.
* 串行 / Serial (257 ms) · The effect of thermal expansion can be ignored only when the temperature difference is less than 15 K.
* 数值与标记 / values ✓/✓ · 热膨胀 / expansion ✓/✓ · 仅 / only ✓/✓ · 小于 / below ✓/✓

### 11 · 回归系数的点估计为 0.24，95% 置信区间为 0.12 至 0.36。

* 参考 / Reference · The point estimate of the regression coefficient was 0.24, with a 95% confidence interval of 0.12 to 0.36.
* 并行 / Batch · The point estimate of the regression coefficient is 0.24, with a 95% confidence interval of 0.12 to 0.36.
* 串行 / Serial (385 ms) · The point estimate of the regression coefficient is 0.24, with a 95% confidence interval of 0.12 to 0.36.
* 数值与标记 / values ✓/✓ · 回归 / regression ✓/✓ · 置信区间 / interval ✓/✓

### 12 · 即使相关系数达到 0.87，也不能据此推断因果关系。

* 参考 / Reference · Even a correlation coefficient of 0.87 does not justify a causal inference.
* 并行 / Batch · Even if the correlation coefficient reaches 0.87, it cannot be used to infer a causal relationship.
* 串行 / Serial (285 ms) · Even if the correlation coefficient reaches 0.87, it cannot be used to infer a causal relationship.
* 数值与标记 / values ✓/✓ · 相关 / correlation ✓/✓ · 因果 / causality ✓/✓ · 不能 / negation ✓/✓

### 13 · 当 p &lt; 0.01 时，我们拒绝零假设，但未估计效应量。

* 参考 / Reference · When p &lt; 0.01, we rejected the null hypothesis but did not estimate the effect size.
* 并行 / Batch · When p &lt; 0.01, we reject the null hypothesis, but we did not estimate the effect size.
* 串行 / Serial (301 ms) · When p &lt; 0.01, we reject the null hypothesis, but we do not estimate the effect size.
* 数值与标记 / values ✓/✓ · 判据 / criterion ✓/✓ · 拒绝 / rejection ✓/✓ · 零假设 / null ✓/✓ · 效应量 / effect size ✓/✓ · 未估计 / negation ✓/✓

### 14 · 由于分布右偏，我们报告中位数和四分位距，而非均值和标准差。

* 参考 / Reference · Because the distribution was right-skewed, we reported the median and interquartile range rather than the mean and standard deviation.
* 并行 / Batch · Due to the right-skewed distribution, we report the median and interquartile ranges, rather than the mean and standard deviation.
* 串行 / Serial (342 ms) · Due to the right-skewed distribution, we report the median and interquartile ranges, rather than the mean and standard deviation.
* 中位数 / median ✓/✓ · 四分位距 / IQR ✓/✓ · 而非 / contrast ✓/✓

### 15 · 忽略组内相关性可能低估标准误 [11]。

* 参考 / Reference · Ignoring within-group correlation may underestimate the standard error [11].
* 并行 / Batch · Ignoring within-group correlations may lead to underestimation of the standard error [11].
* 串行 / Serial (237 ms) · Ignoring within-group correlations may lead to underestimation of the standard error [11].
* 数值与标记 / values ✓/✓ · 标准误 / standard error ✓/✓ · 低估 / underestimate ✓/✓ · 可能 / hedge ✓/✓

### 16 · 我们仅使用训练集估计归一化参数，以避免数据泄漏。

* 参考 / Reference · We estimated the normalization parameters using only the training set to avoid data leakage.
* 并行 / Batch · We use only the training set to estimate the normalization parameters, in order to avoid data leakage.
* 串行 / Serial (257 ms) · We use only the training set to estimate the normalization parameters, in order to avoid data leakage.
* 训练 / training ✓/✓ · 泄漏 / leakage ✓/✓ · 仅 / only ✓/✓

### 17 · 在双盲实验中，研究人员和受试者均不知道分组结果。

* 参考 / Reference · In the double-blind experiment, neither the researchers nor the participants knew the group assignments.
* 并行 / Batch · In a double-blind experiment, both the researchers and the subjects are unaware of the grouping results.
* 串行 / Serial (257 ms) · In a double-blind experiment, both the researchers and the subjects are unaware of the grouping results.
* 双盲 / double blind ✓/✓ · 未知 / unaware ✓/✓ · 受试者 / participants ✓/✓

### 18 · 空白对照组不含催化剂，其余条件保持不变。

* 参考 / Reference · The blank control contained no catalyst, and all other conditions were held constant.
* 并行 / Batch · The blank control group does not contain any catalysts, and all other conditions remain unchanged.
* 串行 / Serial (227 ms) · The blank control group does not contain any catalysts, and all other conditions remain unchanged.
* 对照 / control ✓/✓ · 催化剂 / catalyst ✓/✓ · 不含 / absence ✓/✓ · 不变 / constant ✓/✓

### 19 · 与基线相比，交叉验证的平均绝对误差降低了 6.5% [14]。

* 参考 / Reference · Compared with the baseline, the cross-validated mean absolute error decreased by 6.5% [14].
* 并行 / Batch · Compared to the baseline, the average absolute error for cross-validation decreased by 6.5% [14].
* 串行 / Serial (287 ms) · Compared to the baseline, the average absolute error for cross-validation decreased by 6.5% [14].
* 数值与标记 / values ✓/✓ · 交叉验证 / validation ✓/✓ · 绝对误差 / MAE ✓/✓ · 降低 / decrease ✓/✓

### 20 · 在低温试验中，仪器的零点偏移约为 −0.3 V，仍需独立验证。

* 参考 / Reference · In the low-temperature test, the instrument had a zero offset of approximately −0.3 V, which still requires independent verification.
* 并行 / Batch · In the low-temperature tests, the zero-point offset of the instrument is approximately -0.3 V, and it still requires independent verification.
* 串行 / Serial (362 ms) · In the low-temperature tests, the zero-point offset of the instrument is approximately -0.3 V, and it still requires independent verification.
* 数值与标记 / values ✓/✓ · 近似 / approximation ✓/✓ · 独立 / independent ✓/✓ · 待验证 / pending ✓/✓

## 另加 12 句 · Twelve additional examples

以下新例句检查词表中另外 12 个术语是否出现在译文里。12 项均命中，未评估全文语义。<br>
Each new sentence targets a different glossary entry. All 12 preferred terms appeared. This check covers terminology alone.

| 原文 · Source | 本地译文 · Local output | 术语 · Term |
| --- | --- | --- |
| 与阴性对照相比，处理组的平均信号强度可能增加。 | Compared to the negative control, the average signal intensity of the treated group may increase. | negative control |
| 阳性对照的测量结果只能用于检查仪器的响应。 | The results of the positive control can only be used to test the response of the instrument. | positive control |
| 研究人员在重新估计组间差异时考虑了样本量的影响。 | The researchers took into account the impact of sample size when re-estimating the between-group difference. | between-group difference |
| 未记录的混杂因素可能影响结果的解释。 | Unrecorded confounding factors may affect the interpretation of the results. | confounding factor |
| 假阳性会使故障报警系统的可靠性降低。 | False positives can reduce the reliability of the fault alarm system. | false positive |
| 我们根据独立测试集上的分类结果绘制混淆矩阵。 | We construct a confusion matrix based on the classification results obtained from the independent test set. | confusion matrix |
| 这些现象可能与模型过拟合有关。 | These phenomena may be related to overfitting of the model. | overfitting |
| 在训练初期，梯度消失可能降低收敛速度。 | In the early stages of training, vanishing gradients may reduce the rate of convergence. | vanishing gradient |
| 泊松比是一个无量纲量。 | Poisson's ratio is a dimensionless quantity. | Poisson's ratio |
| 温度升高会改变试件的剪切模量。 | An increase in temperature can alter the shear modulus of the specimens. | shear modulus |
| 本研究测定了不同温度下材料的热扩散率。 | This study determined the thermal diffusivity of materials at various temperatures. | thermal diffusivity |
| 在低温下，比热容通常随温度变化。 | At low temperatures, the specific heat capacity generally changes with temperature. | specific heat capacity |
