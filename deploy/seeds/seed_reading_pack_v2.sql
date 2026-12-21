-- =============================================================================
-- Reading pack v2: 6 original Academic Reading practice exams + 1 Full Mock Test
-- Target DB: exam-db.  All content is original clean-room English (fictional names/data).
-- Exam ids 40000000-0000-4000-8101-00000000000{1..7}; children 41/42/43/44000000-0000-4000-8101-*.
-- Covers all 19 canonical question types (see per-type matrix in the delivery report).
-- Idempotent: fixed ids + ON CONFLICT ("Id") DO UPDATE.  Images: /media/reading/*.svg (frontend public/).
-- =============================================================================

BEGIN;

INSERT INTO exams ("Id","Slug","Title","DescriptionMd","Category","Level","Status","DurationMin","VisibilityScope","CreatedAt") VALUES
('40000000-0000-4000-8101-000000000001','ielts-reading-practice-bees-on-the-rooftop','Bees on the Rooftop','IELTS Academic Reading practice (B1): urban beekeeping. True/False/Not Given, multiple choice, sentence completion, short answer, matching sentence endings and note completion.','IELTS','B1','PUBLISHED',20,'PUBLIC',NOW()),
('40000000-0000-4000-8101-000000000002','ielts-reading-practice-from-bottle-to-bottle','From Bottle to Bottle: The Journey of Recycled Glass','IELTS Academic Reading practice (B1): glass recycling. Matching information, flow chart, diagram labelling, multiple choice (multiple), note completion and True/False/Not Given.','IELTS','B1','PUBLISHED',20,'PUBLIC',NOW()),
('40000000-0000-4000-8101-000000000003','ielts-reading-practice-lost-harbour-marlow-quay','The Lost Harbour of Marlow Quay','IELTS Academic Reading practice (B2): local history. Matching headings, map labelling, classification, table completion, short answer and multiple choice.','IELTS','B2','PUBLISHED',20,'PUBLIC',NOW()),
('40000000-0000-4000-8101-000000000004','ielts-reading-practice-growing-up-not-out','Growing Up, Not Out: The Case for the Vertical Farm','IELTS Academic Reading practice (B2): vertical farming. Yes/No/Not Given, matching features, matching information, diagram labelling, summary completion and picture multiple choice.','IELTS','B2','PUBLISHED',20,'PUBLIC',NOW()),
('40000000-0000-4000-8101-000000000005','ielts-reading-practice-sleep-and-the-making-of-memory','Sleep and the Making of Memory','IELTS Academic Reading practice (C1): sleep research. Matching headings, matching endings, sentence completion, table completion, form completion, flow chart and multiple choice (multiple).','IELTS','C1','PUBLISHED',20,'PUBLIC',NOW()),
('40000000-0000-4000-8101-000000000006','ielts-reading-practice-counting-puffins-skerry-island','Counting Puffins on Skerry Island','IELTS Academic Reading practice (C1): seabird conservation. Yes/No/Not Given, matching features, map labelling, classification, summary completion with a word bank, form completion and picture multiple choice.','IELTS','C1','PUBLISHED',20,'PUBLIC',NOW()),
('40000000-0000-4000-8101-000000000007','ielts-reading-full-mock-test-1','IELTS Academic Reading Full Mock Test 1','Full-length IELTS Academic Reading mock test: three original passages, 40 questions, 60 minutes. Covers True/False/Not Given, Yes/No/Not Given, sentence and summary completion, short answer, matching information, matching headings, matching features and multiple choice.','IELTS','B2','PUBLISHED',60,'PUBLIC',NOW())
ON CONFLICT ("Id") DO UPDATE SET
  "Slug" = EXCLUDED."Slug",
  "Title" = EXCLUDED."Title",
  "DescriptionMd" = EXCLUDED."DescriptionMd",
  "Category" = EXCLUDED."Category",
  "Level" = EXCLUDED."Level",
  "Status" = EXCLUDED."Status",
  "DurationMin" = EXCLUDED."DurationMin",
  "VisibilityScope" = EXCLUDED."VisibilityScope";

INSERT INTO exam_sections ("Id","ExamId","Idx","Title","InstructionsMd","PassageMd") VALUES
('41000000-0000-4000-8101-000000010001','40000000-0000-4000-8101-000000000001',1,'Passage 1: Bees on the Rooftop','Read the passage and answer the questions that follow. You have about 20 minutes.','## Bees on the Rooftop

### Paragraph A

For a long time, people thought of honeybees as creatures of the countryside, buzzing around orchards and wild meadows. Today, however, thousands of hives stand on the roofs of offices, schools and car parks in the middle of cities. In the northern city of Brindle, a community group called Hive Together placed six hives on the roof of the central library in 2014. Within ten years the scheme had grown to more than two hundred hives, and its volunteers had trained about four hundred new beekeepers.

### Paragraph B

Cities turn out to be surprisingly good places for bees. Parks, gardens, window boxes and flowering street trees, especially lime trees, provide food in almost every month of the year. A farm field of oilseed rape, by contrast, is covered in flowers for only a few weeks and then offers nothing at all. Cities are also slightly warmer than the land around them, often by about two degrees. This means that city bees can start collecting nectar earlier in spring and carry on later in autumn. In addition, gardeners in towns tend to use fewer chemical sprays than large farms do.

### Paragraph C

Life on a rooftop is not always easy, though. In summer a flat roof can become extremely hot, so hives need some shade, and on very hot days a colony may use a litre of water to cool the hive. Beekeepers therefore place shallow dishes of water, with stones for the bees to stand on, close to the hives. Some districts of Brindle also have very few plants, and bees from hives there have to fly a long way to find food. Neighbours sometimes worry about stings. Experienced beekeepers point out that honeybees are usually gentle when they are away from the hive, and Hive Together runs free evening classes so that local people can learn how to behave around the insects.

### Paragraph D

The beekeeper''s year follows the seasons. In spring, volunteers open each hive once a week to look for signs of swarming, which happens when the old queen leaves with about half of the workers to start a new colony. Honey is collected in July and August, and a single hive can produce around twenty kilograms in a good year. In autumn the beekeepers feed the bees sugar syrup if their own stores are low, and they make the entrance of the hive smaller so that wasps cannot get in. In winter the hive is left alone. The bees form a tight ball, called a cluster, around the queen and shiver to keep her warm until spring returns.

### Paragraph E

The honey itself has become a small local business. Because the hives are scattered across the city, each district produces honey with a slightly different flavour, and scientists can identify the flowers the bees visited by examining the tiny grains of pollen in each jar. Hive Together sells its honey at the Saturday market in small jars. Each jar carries a label giving the name of the district where the bees live, and many customers collect several different labels. The money pays for equipment, for training and for new flowering plants on public land.

### Paragraph F

Not everyone is convinced that more hives are a good idea. Honeybees are only one of hundreds of bee species, and most of the others live alone rather than in colonies. Researchers at Brindle University counted visits to flowers in parks during two summers. They found that in areas with very many hives, wild bees visited fewer flowers, probably because the honeybees had already taken the nectar. As a result, Hive Together now limits the number of hives in each part of the city so that wild bees still have enough flowers to visit. It has also built small "bee hotels", blocks of wood with holes in them, where solitary bees can lay their eggs.

### Paragraph G

Hive Together also visits local schools, where children watch a hive through a glass panel and taste the honey. The group would like to double the number of hives by 2030, but it has promised to do so only in places where its flower maps show that there is enough food for every insect.
'),
('41000000-0000-4000-8101-000000020001','40000000-0000-4000-8101-000000000002',1,'Passage 1: From Bottle to Bottle','Read the passage and answer the questions that follow. You have about 20 minutes.','## From Bottle to Bottle: The Journey of Recycled Glass

### Paragraph A

Glass is one of the few materials that can be recycled again and again without losing quality. A bottle dropped into a recycling bin today can be melted down and made into a new bottle within a few weeks, and this can happen over and over. Making glass from recycled material uses roughly a quarter less energy than making it from raw sand, soda ash and limestone, because the crushed glass melts at a lower temperature. Every tonne of recycled glass also saves about 1.2 tonnes of raw material. Even so, in many countries a large share of used glass still ends up in landfill.

### Paragraph B

The journey begins at the kerbside or the bottle bank. Collection lorries carry the glass to a sorting plant, where workers first remove obvious rubbish such as plastic bags and metal lids. The glass is then crushed into small pieces called cullet. Magnets lift out any remaining steel, and a stream of air blows away paper labels and plastic rings. At this stage the cullet is a mixture of green, brown and clear fragments, and this is a problem: a single piece of brown glass in a batch of clear glass can spoil the colour of thousands of new jars.

### Paragraph C

To prevent this, modern plants use an optical sorting machine. The cullet is poured into a hopper at one end of the machine and falls onto a vibrating feeder, which spreads it into a thin, even layer on a fast-moving conveyor belt. As each fragment passes beneath a camera, the machine photographs it and decides what colour it is. Small jets of compressed air are fitted at the end of the belt. When the camera detects a piece of the wrong colour, the jets fire in a fraction of a second and blow it sideways into a separate funnel. Correctly coloured glass simply falls off the end of the belt into a collecting bin. The best machines can check several tonnes of glass every hour and reach an accuracy of more than ninety-nine per cent.

### Paragraph D

Once sorted, the cullet is washed to remove dust and the last traces of food. It is then mixed with a small amount of fresh sand, soda ash and limestone and sent to a furnace heated to about 1,500 degrees Celsius. The molten glass is cut into glowing drops, which are dropped into moulds and blown into shape with compressed air. The new bottles are then slowly cooled in a long oven called an annealing lehr, a step that stops them from cracking, and finally they are inspected, packed and delivered to the companies that fill them.

### Paragraph E

Not all glass can go into the same furnace. Heat-resistant glass used for ovenware, the thin glass of drinking glasses, window panes and light bulbs all melt at different temperatures and contain different chemicals. Even a small amount of such material in the cullet can leave tiny stones in a finished bottle, which may then crack. For this reason, local councils ask residents to put only bottles and jars into their glass bins, and plants check each load carefully for contaminants.

### Paragraph F

Collection methods also affect how much glass is saved. Countries that charge a small deposit on every bottle usually recover more than nine bottles in every ten, while those that rely on public bins often recover fewer than seven. Deposit schemes produce cleaner glass because bottles are returned separately, but they require shops to take back bottles and store them. Some cities now combine the two systems, offering a refund for bottles and keeping bottle banks for other jars.

### Paragraph G

Glass will probably never be a perfect closed loop, because some containers are broken, buried or kept as ornaments. Nevertheless, plants that use more than seventy per cent recycled material are becoming common, and engineers are experimenting with furnaces that run on electricity from wind and solar power. If these ideas succeed, the next bottle on the supermarket shelf may be made almost entirely from the bottles of the past.
'),
('41000000-0000-4000-8101-000000030001','40000000-0000-4000-8101-000000000003',1,'Passage 1: The Lost Harbour of Marlow Quay','Read the passage and answer the questions that follow. You have about 20 minutes.','## The Lost Harbour of Marlow Quay

### Paragraph A

The harbour at Marlow Quay began as little more than a muddy landing place where fishermen from a handful of cottages dragged their boats ashore. The first wooden quay was built in the 1290s, paid for by a local abbot who wanted a safe place to load the salt that his monks produced on the nearby marshes. Soon afterwards a stone warehouse was added beside it to keep the salt dry, and its lower walls, which date from the 1390s, are still standing. By the end of the fifteenth century the settlement had a market charter, three inns and regular trade with ports across the North Sea.

### Paragraph B

The town''s golden age came in the eighteenth century. Merchants grew rich importing timber, wine and tobacco and exporting wool and cured fish, and they wanted buildings that displayed their success. The stone Customs House, completed in 1768, allowed officers to inspect and tax cargo as it was unloaded. A harbour master''s house followed in 1775, built of red brick with tall windows facing the water so that its occupant could watch every ship arrive. Along Quay Street, merchants constructed tall town houses and a set of assembly rooms where dances and auctions were held. The population doubled between 1750 and 1830.

### Paragraph C

The layout of the old harbour is recorded in a detailed plan drawn in 1840. Quay Street runs along the water''s edge, with two wooden jetties pushing out into the harbour. Church Lane climbs north from the middle of the quay, and Mill Row crosses it at right angles on the western side. The Customs House stood at the far eastern end of Quay Street, right beside the longer of the two jetties, so that officers could examine cargo as soon as it was landed. On the western side of Church Lane, the first building south of Mill Row was the fish market, a long hall with open sides. The rope walk, where hemp was twisted into rope, occupied a long, narrow plot in the far north-western corner of the town, above Mill Row, and the sailmaker''s loft stood beside it, closer to Church Lane. The church itself was set back from the water on the eastern side of Church Lane, in the northern part of the town. At the western end of the quay, near the shorter jetty, stood the old salt warehouse.

### Paragraph D

The town''s fortunes changed after 1850. When the railway reached the neighbouring town of Eastham in 1862, merchants found it cheaper to send goods by train than by sea. At the same time, ships were getting bigger. The new iron steamships needed deeper water, but the river had begun to silt up, and the channel into Marlow Quay became too shallow for them. Dredging was expensive, and the council could not afford it. By 1880 only small fishing boats used the harbour, and several of the great merchant families had moved away or gone bankrupt.

### Paragraph E

Yet the town did not die. A tinned-fish cannery opened on the quay in 1871 and, for almost eighty years, gave work to hundreds of local people, many of them women. An iron lighthouse, erected at the end of the longer jetty in 1865, guided the fishing fleet home through the evening mists. The cannery''s tall brick chimney became the best-known landmark in the town. It closed in 1950, when overfishing had emptied the nearby fishing grounds, and for the next forty years the quay was largely abandoned.

### Paragraph F

Interest in the harbour revived in the 1990s. In 1996, during a survey before the building of a new sea wall, divers found the oak remains of the original wooden quay lying under two metres of mud. Archaeologists dated the timbers to the 1290s, which proved that the abbot''s quay was older than anyone had believed. Local volunteers founded the Marlow Quay Society, which raised money to clean and repair the Customs House and the salt warehouse. In 2009 the harbour was reopened to small sailing boats, and in 2012 the society opened a walking route with twelve information boards, each telling the story of a building shown on the 1840 plan.

### Paragraph G

Today the harbour attracts about eighty thousand visitors a year, and cafés occupy several of the former merchants'' houses. The society welcomes the income but warns that tourism must not be allowed to dominate. Its chairwoman has argued that a harbour that is only a museum is half dead, and that the boats that come and go matter as much as the old stones. For that reason the society hopes to keep working fishing boats in the harbour and to protect their moorings, even though yachts would pay far higher fees.
'),
('41000000-0000-4000-8101-000000040001','40000000-0000-4000-8101-000000000004',1,'Passage 1: Growing Up, Not Out','Read the passage and answer the questions that follow. You have about 20 minutes.','## Growing Up, Not Out: The Case for the Vertical Farm

### Paragraph A

By 2050, around two-thirds of the world''s people are expected to live in cities, while the farmland that feeds them will lie hundreds of kilometres away. A growing number of engineers believe that part of the answer is to move farming into the city itself. Vertical farms, in which crops are grown in stacked trays inside a building, have been promoted as a clean, efficient way of feeding urban populations. Some of the enthusiasm is justified. Some of it, I will argue, is hype.

### Paragraph B

The basic design is simple. A tower contains several levels, and on each level a tray of plants sits beneath a panel of LED lights, which replace the sun. The plants are not grown in soil. Their roots hang in water enriched with nutrients, a method known as hydroponics. A tank at the base of the tower stores this solution, and a pump moves it up through the building to each tray. Sensors placed among the plants measure temperature, humidity and the strength of the solution, and a computer adjusts the lights and the flow automatically, so no one needs to check the crops by hand.

### Paragraph C

The advantages are real. Because the water is recycled, a vertical farm can use up to ninety-five per cent less water than a field. The closed environment keeps pests out, so no pesticides are needed, and crops can be harvested every month of the year. Since a tower can stand next to a supermarket, the cost and pollution of transport are also cut. Dr Ines Calloway, an agricultural engineer who has designed three commercial towers, regards the water saving as reason enough to adopt the technology in dry regions. "In some countries," she says, "fresh water, not land, is the limiting factor."

### Paragraph D

The difficulty is electricity. Lights are the largest single cost, and a trial farm in the Netherlands found that its energy use was low from morning until late afternoon and then climbed sharply when the lights were switched on in the evening to take advantage of cheaper night-time power. According to Professor Marcus Lindqvist, an economist who has studied the finances of forty vertical farms, these costs mean that only high-value crops can make a profit. Herbs and salad leaves sell for a high price per kilogram, he points out, but wheat or rice never will. "Vertical farms will remain a niche business," he predicts, "serving restaurants and wealthy shoppers."

### Paragraph E

What of the food itself? Dr Priya Raman, a nutrition scientist, has compared leaves grown indoors with those from fields and found that, for vitamins and minerals, the indoor crop can be as nutritious as the outdoor one. Taste is a more complicated matter, and she admits that very little is known about the long-term effects of eating hydroponic food. Nevertheless, Dr Raman is enthusiastic about one use of vertical farms. Placing small units in schools and hospitals, she believes, would give children and patients in poor neighbourhoods easy access to fresh vegetables, something that many corner shops do not offer.

### Paragraph F

My own view lies between these positions. The claim that vertical farms will replace field agriculture is simply unrealistic. Most of the world''s calories come from cereals, and growing them under artificial light would demand enormous amounts of energy. For salad crops, however, the economics look much better, especially if farms are powered by wind and solar electricity, whose cost has fallen steadily. It would be a mistake, therefore, to dismiss the technology merely because its supporters have exaggerated its promise.

### Paragraph G

Design, too, is improving. Engineers have long known that plants on the lower levels of a tower receive less light than those at the top. A recent trial in Germany tested several tray arrangements, including a single column, a straight row, a staircase pattern and a ring in which the trays circle a central light source. The ring design gave the most even light to every plant and raised the yield by about one fifth. If results like these can be repeated at commercial scale, the vertical farm may yet earn a lasting place on the edge of our cities, though not at the centre of our food supply.
'),
('41000000-0000-4000-8101-000000050001','40000000-0000-4000-8101-000000000005',1,'Passage 1: Sleep and the Making of Memory','Read the passage and answer the questions that follow. You have about 20 minutes.','## Sleep and the Making of Memory

### Paragraph A

Generations of students have believed that the best way to prepare for an examination is to stay up all night with a textbook. The belief rests on an old assumption that sleep is a passive state, a kind of switching off in which the brain simply rests. Over the past thirty years, that assumption has been overturned. Brain scans and laboratory experiments now suggest that sleep is a period of intense activity, during which fragile new experiences are turned into durable memories. Scientists call this process consolidation, and they increasingly regard it as one of the main reasons why we sleep at all.

### Paragraph B

A night''s sleep is made up of cycles that last about ninety minutes each, and within every cycle the brain passes through distinct stages. In slow-wave sleep, which is the deepest stage, the brain produces large, slow waves of electrical activity, and the sleeper is very hard to wake. In rapid eye movement, or REM, sleep, the pattern of brain activity looks surprisingly like that of a person who is awake, and the eyes dart beneath closed lids. Slow-wave sleep dominates the early part of the night, whereas REM periods become steadily longer towards the morning. Because the two stages are so different, researchers suspect that they serve different purposes.

### Paragraph C

One of the most cited experiments was carried out in 2019 by a team led by Dr Elena Voss at the Harlow Institute. The team recruited forty-eight volunteers aged between eighteen and twenty-five, all of them healthy and none of them regular night workers. In the evening, each volunteer learned a list of forty pairs of unrelated words. Half of the group was then allowed to sleep for eight hours in the laboratory, while the other half stayed awake under supervision, watching films and playing games. Twelve hours after learning, the volunteers were tested on how many of the word pairs they could remember.

### Paragraph D

The results were striking. On average, the volunteers who had slept recalled about twenty per cent more word pairs than those who had stayed awake. When the volunteers were tested again a week later, the gap had not closed: the memories of the sleepers showed much less decay, even though both groups had enjoyed several normal nights of sleep in the meantime. Dr Voss concluded that the first night after learning is especially important, and that a memory which is not consolidated at that stage may never become fully secure.

### Paragraph E

How does the brain achieve this? During the day, new experiences are first stored temporarily in a small structure deep in the brain called the hippocampus. During slow-wave sleep, the hippocampus replays the activity of the day in a compressed form, rather like a recording being played at high speed. These replays are passed to the cortex, the brain''s outer layer, which gradually builds them into a permanent store. REM sleep seems to play a different role. During this stage the brain links the new material to what is already known, which may explain why people sometimes wake up with a solution to a problem that baffled them the evening before.

### Paragraph F

Not every scientist is persuaded that the findings can be applied directly to everyday life. Critics point out that the Harlow volunteers were all young and healthy, so the results may not hold for older people, or for those who sleep badly. They also observe that lists of unrelated word pairs are very unlike the rich material that students actually learn from lectures and books. Finally, keeping people awake all night is stressful, and stress itself can damage memory, so some of the difference between the groups may have had nothing to do with sleep as such. Dr Voss accepts these objections and describes her study as a first step rather than a final answer.

### Paragraph G

For the moment, the practical advice is modest. Most sleep scientists suggest that students should do their studying earlier in the day and keep the hours before bed for light revision, so that the brain has a full night in which to do its work. All-night revision, they argue, is likely to be counterproductive. A short afternoon nap of about ninety minutes may also help, because it is long enough to contain both slow-wave and REM sleep. None of this means that sleep can replace study; it means only that the two work best together.
'),
('41000000-0000-4000-8101-000000060001','40000000-0000-4000-8101-000000000006',1,'Passage 1: Counting Puffins on Skerry Island','Read the passage and answer the questions that follow. You have about 20 minutes.','## Counting Puffins on Skerry Island

### Paragraph A

Skerry Island lies three kilometres off the north coast and is home to one of the largest puffin colonies in the region. Counts have been made every ten years or so since 1998, and they tell a worrying but ultimately hopeful story. In 1998 the observers recorded about 4,200 breeding pairs. By 2008 that number had fallen to 2,600, and in 2018 it was still only 2,500. The 2023 survey, however, found around 4,000 pairs, the first sign in a generation that the decline had been reversed. The colony is not yet as large as it was in 1998, but it is close.

### Paragraph B

Scientists disagree about what caused the fall and what caused the recovery. Dr Nora Falk, an ornithologist who has worked on the island for twenty years, blames rats. In 2003 a fishing boat was wrecked on the south shore, and brown rats from the vessel swam ashore. They multiplied quickly and ate eggs and young chicks in the burrows. Dr Falk points out that the decline began almost immediately after the wreck and that numbers began to climb again only after the rats had been removed in 2013.

### Paragraph C

Dr Femi Adeyemi, a marine biologist, is not convinced. He argues that puffins feed their chicks almost entirely on sand eels, small fish whose numbers have fallen in warmer seas, and that without enough fish chicks starve whatever happens on land. In his view the crucial change was the introduction of fishing limits around the island in 2015, which allowed sand eels to recover. The island''s warden, Callum Rae, has watched the colony for most of his working life and takes a middle position. In his opinion both measures were needed, and he doubts that either would have been enough by itself.

### Paragraph D

The field station that supports this work is small. From the landing jetty on the south-west shore, a footpath runs north-east across the island. The first building a visitor reaches is the boat store, which stands beside the start of the path. A little further along, on the north side of the path, is the bunkhouse where visiting researchers sleep, and beyond it, still on the north side, the kitchen and common room. On the opposite, southern side of the path stands the laboratory, roughly halfway along, and a small generator hut lies to the south-east, away from the path. The path ends at an observation hide on the north-eastern cliff, from which the main colony can be watched without disturbing the birds.

### Paragraph E

Puffins are not the only seabirds on Skerry. They nest in burrows, which they dig in the thin turf on the grassy slopes. Guillemots, by contrast, lay their single egg directly on narrow ledges on the sea cliffs, where thousands of birds stand shoulder to shoulder. Razorbills prefer crevices among the boulders at the foot of the cliffs, where the egg is sheltered from gulls. Each species therefore needs a different part of the island, which is one reason why the wardens manage the whole island rather than the puffin slopes alone.

### Paragraph F

Counting puffins is harder than it sounds. The adults spend most of the day far out at sea, so observers cannot simply count the birds they see. Instead, they count burrows. A small camera mounted on a flexible pole is pushed into each burrow, and any burrow that holds an egg or a chick is recorded as occupied. The method is slow, and a team of six needs about a week to survey the main slopes. However, it gives a much more reliable estimate of the breeding population than any count of flying birds.

### Paragraph G

Visitors are welcome, but numbers are limited because the burrows collapse easily under careless feet. A maximum of twelve guests may stay on the island at any time, and no one may stay for more than three nights. Booking is essential, and the boat from the mainland leaves at half past eight in the morning. The rat-removal programme cost a great deal of money, and the writer of this article believes it was money well spent: without it, the colony could hardly have recovered. Whether fishing limits were equally important is a question that further counts, in 2028 and beyond, should help to answer.
'),
('41000000-0000-4000-8101-000000070001','40000000-0000-4000-8101-000000000007',1,'Passage 1: The Return of the Beaver','You should spend about 20 minutes on **Questions 1–13**, which are based on Reading Passage 1 below.','## The Return of the Beaver

### Paragraph A

Until about five hundred years ago, the Eurasian beaver was a common sight on the rivers of Britain. Then it vanished. Hunters prized its thick fur and a substance called castoreum, which was used in medicine and perfume, and by the sixteenth century the animal had been hunted to extinction across the island. Other European countries lost their beavers too, but from the 1920s several of them began to bring the animals back. In 2015, the Tarn Valley Trust became one of the first British organisations to follow their example, releasing two beaver families into a fenced wetland of forty hectares.

### Paragraph B

Beavers are often called ecosystem engineers, and with good reason. They cut down small trees with their teeth and use the branches, together with mud and stones, to build dams across streams. Behind each dam a pond forms, and in the middle of the pond the beavers build a lodge, a dome of sticks with an underwater entrance that protects the family from predators. A single family can fell around two hundred trees in a year. Far from killing the woodland, this cutting often encourages the stumps to sprout new shoots, creating a denser and more varied habitat. Beavers are mostly active at night, and a family of up to six animals, a pair of adults with their young from the past two years, shares a single lodge. The young leave to find a territory of their own when they are two years old.

### Paragraph C

The most surprising benefit of the Tarn Valley project concerned flooding. The village of Ashby lies a few kilometres downstream, and it has been flooded several times in recent decades. After the beavers had built their dams, researchers from the nearby university measured the speed of the water during heavy rain. They found that the dams slowed the flow so effectively that flood peaks in Ashby fell by thirty per cent. The ponds also trap sediment that would otherwise wash into the river, and the water that leaves the wetland is noticeably cleaner than the water that enters it.

### Paragraph D

The effects on wildlife have been equally striking. Within five years the number of amphibian species recorded in the wetland had risen from three to six, and several rare dragonflies had moved in. Birds such as kingfishers and teal now nest around the ponds, which did not offer enough shelter before the beavers arrived. The picture for fish is less clear. Dams can block migrating trout, and the Trust has dug small bypass channels around the biggest ones. Whether these channels are sufficient has not yet been established, and monitoring continues.

### Paragraph E

Not everyone welcomes the animals. Beavers can flood fields, block drainage ditches and cut down valuable trees, and several farmers in the valley remain firmly opposed to the project. To reduce conflict, the Trust now fits flow devices, which are pipes that pass through a dam and keep the pond at a safe level. Each device costs around £800, and the Trust pays for them. It has also set up a compensation fund for landowners who lose crops. Its staff admit, however, that devices do not work in every situation, and that some disputes can only be settled by moving the beavers.

### Paragraph F

Public opinion has generally been favourable. A survey of six hundred local people carried out in 2022 found that seventy-one per cent supported the project, and many said that they had enjoyed walking near the ponds and watching the animals at dusk. The Trust has since opened a small visitor trail, which attracts several thousand people each year, and local cafés report a rise in custom from walkers. Schools in the valley now bring pupils to the trail to learn about rivers, and the Trust employs a part-time guide for the busiest weekends.

### Paragraph G

The long-term question is whether beavers will be allowed to spread beyond fenced sites. The Government is expected to announce its decision on wild releases in 2026. The Trust argues that releases should take place only in river systems where landowners are willing to accept the animals and where the benefits for flood control are likely to be greatest. If that policy is adopted, the Tarn Valley may be remembered as the place where Britain relearned how to live with an animal it once drove away.
'),
('41000000-0000-4000-8101-000000070002','40000000-0000-4000-8101-000000000007',2,'Passage 2: Measuring Time: From Shadows to Atoms','You should spend about 20 minutes on **Questions 14–26**, which are based on Reading Passage 2 below.','## Measuring Time: From Shadows to Atoms

### Paragraph A

People have tried to measure time for at least five thousand years. The earliest instruments were sundials, which tell the hour from the position of a shadow. They were useful but obviously limited, since they do not work at night or on cloudy days. To solve this problem, the Egyptians and later the Greeks developed water clocks, in which water dripped at a steady rate from one vessel into another and the level in the second vessel showed how much time had passed. In ancient Athens, such clocks were used in the law courts to limit the length of speeches, so that no speaker could talk for longer than the time he had been given.

### Paragraph B

The first mechanical clocks appeared in European monasteries in the late thirteenth century. Monks needed to know when to pray, and a machine that could ring a bell at fixed times was more reliable than a monk who had fallen asleep. These early clocks were driven by falling weights and regulated by a device called a verge escapement, which released the energy in small, regular steps. They were not accurate, however; a good clock could lose as much as thirty minutes in a day, and it had to be reset regularly using a sundial. In the fourteenth century, towns began to build large clocks in their squares, partly for convenience and partly as symbols of civic pride.

### Paragraph C

A major advance came in 1656, when the Dutch scientist Christiaan Huygens built the first pendulum clock. The idea was not entirely new. Some seventy years earlier the Italian scientist Galileo had noticed that a swinging lamp in a cathedral took the same time to complete each swing, however wide the swing was. Galileo never managed to build a working clock based on his observation, but Huygens did. His design reduced the error of the best clocks from many minutes to about fifteen seconds a day, and within a few decades the pendulum clock was the standard throughout Europe.

### Paragraph D

Accurate time mattered most at sea. A ship''s position east or west can be calculated only if the navigator knows the exact time at a fixed place, such as the port of departure. A pendulum, however, cannot swing steadily on a rolling ship. In 1714, the British government offered a large prize to anyone who could solve the problem, and the prize was eventually won by a carpenter named John Harrison. His marine chronometer, completed in the 1760s, used springs rather than a pendulum, and on a voyage of eighty-one days it lost only about five seconds. Harrison''s invention made precise navigation possible, and it saved countless lives.

### Paragraph E

On land, the spread of the railways created a different problem. Until the 1840s, every town set its clocks by the sun, so that noon in one city came several minutes before noon in another. This did not matter when travel was slow, but it made railway timetables almost impossible to write. The British companies therefore adopted a single standard time, which was based on the time at Greenwich, in 1847, and other countries followed. In 1884 an international conference divided the world into time zones, a system that is still in use today.

### Paragraph F

The twentieth century brought two further revolutions. In 1927, an engineer at a laboratory in the United States built the first clock regulated by a quartz crystal, which vibrates at a very steady rate when an electric current is passed through it. Quartz clocks were more accurate than any pendulum, and by 1969 the technology was cheap enough to be fitted into a wristwatch. Today, billions of people carry a device that is more accurate than the most expensive clock of Huygens''s day.

### Paragraph G

The second revolution was the atomic clock. In 1955, the British physicist Louis Essen built the first clock based on the vibrations of caesium atoms. Since 1967, the official definition of the second has been 9,192,631,770 vibrations of a caesium atom. The best modern atomic clocks would not lose a single second in more than one hundred million years. Such precision may seem absurd, but satellite navigation systems depend on it: a clock error of one millionth of a second would place a receiver hundreds of metres from its true position.
'),
('41000000-0000-4000-8101-000000070003','40000000-0000-4000-8101-000000000007',3,'Passage 3: The Four-Day Week: A Quiet Revolution?','You should spend about 20 minutes on **Questions 27–40**, which are based on Reading Passage 3 below.','## The Four-Day Week: A Quiet Revolution?

### Paragraph A

Two years ago, forty companies agreed to take part in an unusual experiment. For six months, their employees would work four days a week instead of five, with no reduction in pay. When the trial ended, thirty-six of the firms decided to keep the shorter week. Supporters called the result a revolution in working life. Sceptics replied that a trial involving forty volunteers proves very little. The truth, as is often the case, seems to lie somewhere in between.

### Paragraph B

The argument for a shorter week rests on the idea that people do not work equally well for every hour of the day. Dr Anneliese Brandt, an organisational psychologist, has spent a decade studying how fatigue affects performance. Tired employees, she says, make more mistakes and spend more time recovering from them. She also believes that much of the working week is simply wasted. "Meetings are the biggest culprit," she says. "In most offices, at least a quarter of them could be shorter or cancelled altogether." Compress the work, she argues, and the same output can be achieved in less time.

### Paragraph C

Business managers who took part in the trial tell similar stories. Ingrid Halvorsen runs a freight company that employs two hundred drivers and office staff. After her firm moved to a four-day week, the number of days lost to sickness fell by a third. Recruitment also became easier, because job applicants saw the shorter week as an attraction. She admits, though, that the first months were difficult. Customers who were used to answers on Friday had to be reassured, and some tasks had to be completely redesigned. A second manager, who runs a small design studio, says that the main change was cultural: staff stopped answering emails late in the evening because they knew that a long weekend was coming, and the whole team began to protect its time more carefully.

### Paragraph D

Not everyone is convinced that the benefits will be shared equally. Professor Samuel Okoye, an economist, points out that the companies in the trial were mostly offices, software firms and small consultancies, where output can be measured and tasks can be rearranged. Nurses, teachers and shop assistants cannot do the same work in fewer hours, because patients, children and customers are only available at certain times. "If the shorter week spreads only to the people who already have the best jobs," he warns, "we will end up with a divided workforce and a great deal of resentment."

### Paragraph E

What do employees themselves think? A survey of three thousand workers in the trial found that seventy per cent reported less exhaustion and a better balance between work and family life. Yet about fifteen per cent said that they felt more stressed, because they were expected to produce the same amount of work in fewer hours. This minority is easy to overlook, but it is a reminder that the shorter week suits some people and some jobs better than others. The survey also found that people with young children valued the extra day most, while those living alone were more likely to say that they would have preferred higher pay.

### Paragraph F

Environmental campaigners have also taken an interest. If people commute four days a week rather than five, the argument goes, transport emissions should fall by a fifth. Dr Mei Tanaka, a transport analyst, is more careful. Her calculations suggest that the outcome depends on how employees use their extra day. If they spend it at home, emissions will indeed fall, but if they take short flights or drive long distances to enjoy a free Friday, the savings may disappear entirely. The environmental case, in other words, remains unproven.

### Paragraph G

My own view is that the evidence is encouraging but not conclusive. The companies in the trial volunteered, which means that they were almost certainly more enthusiastic about the idea than the average employer. Employees'' reports about their own wellbeing, valuable as they are, are also subjective and should be treated with some caution. Governments would be wise to encourage further trials in a wider range of industries, rather than rushing into legislation. Only when we know how the shorter week works in hospitals, schools and factories will we be able to judge whether it is a genuine revolution or merely a fashion for the fortunate.
')
ON CONFLICT ("Id") DO UPDATE SET
  "ExamId" = EXCLUDED."ExamId",
  "Idx" = EXCLUDED."Idx",
  "Title" = EXCLUDED."Title",
  "InstructionsMd" = EXCLUDED."InstructionsMd",
  "PassageMd" = EXCLUDED."PassageMd";

INSERT INTO exam_question_groups ("Id","SectionId","Idx","StartIdx","EndIdx","InstructionMd") VALUES
('42000000-0000-4000-8101-000000010001','41000000-0000-4000-8101-000000010001',1,1,3,'## Questions 1–3
Do the following statements agree with the information in the passage? Choose **TRUE** if the statement agrees with the information, **FALSE** if it contradicts the information, or **NOT GIVEN** if there is no information on this.'),
('42000000-0000-4000-8101-000000010002','41000000-0000-4000-8101-000000010001',2,4,5,'## Questions 4–5
Choose the correct letter, **A**, **B**, **C** or **D**.'),
('42000000-0000-4000-8101-000000010003','41000000-0000-4000-8101-000000010001',3,6,8,'## Questions 6–8
Complete the sentences below. Choose **ONE WORD AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000010004','41000000-0000-4000-8101-000000010001',4,9,10,'## Questions 9–10
Answer the questions below. Choose **NO MORE THAN THREE WORDS** from the passage for each answer.'),
('42000000-0000-4000-8101-000000010005','41000000-0000-4000-8101-000000010001',5,11,12,'## Questions 11–12
Complete each sentence with the correct ending, **A–F**, below.'),
('42000000-0000-4000-8101-000000010006','41000000-0000-4000-8101-000000010001',6,13,14,'## Questions 13–14
Complete the notes below. Choose **ONE WORD AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000020001','41000000-0000-4000-8101-000000020001',1,1,3,'## Questions 1–3
The passage has seven paragraphs, **A–G**. Which paragraph contains the following information? Choose the correct letter, **A–G**.'),
('42000000-0000-4000-8101-000000020002','41000000-0000-4000-8101-000000020001',2,4,4,'## Question 4
The flow chart below shows how a new bottle is made. Put the stages in the correct order.'),
('42000000-0000-4000-8101-000000020003','41000000-0000-4000-8101-000000020001',3,5,7,'## Questions 5–7
Label the diagram of the optical sorting machine. Write the correct word, **NO MORE THAN TWO WORDS**, from the passage for each part.'),
('42000000-0000-4000-8101-000000020004','41000000-0000-4000-8101-000000020001',4,8,10,'## Questions 8–10
Complete the notes below. Choose **ONE WORD AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000020005','41000000-0000-4000-8101-000000020001',5,11,11,'## Question 11
Choose **TWO** letters, **A–E**.'),
('42000000-0000-4000-8101-000000020006','41000000-0000-4000-8101-000000020001',6,12,13,'## Questions 12–13
Do the following statements agree with the information in the passage? Choose **TRUE**, **FALSE** or **NOT GIVEN**.'),
('42000000-0000-4000-8101-000000030001','41000000-0000-4000-8101-000000030001',1,1,3,'## Questions 1–3
The passage has seven paragraphs, **A–G**. Choose the correct heading for the paragraphs below from the list of headings.'),
('42000000-0000-4000-8101-000000030002','41000000-0000-4000-8101-000000030001',2,4,6,'## Questions 4–6
Label the map below. Write the correct letter, **A–H**, for each answer.'),
('42000000-0000-4000-8101-000000030003','41000000-0000-4000-8101-000000030001',3,7,9,'## Questions 7–9
Classify each building as belonging to which period. Choose the correct letter, **A**, **B** or **C**.'),
('42000000-0000-4000-8101-000000030004','41000000-0000-4000-8101-000000030001',4,10,11,'## Questions 10–11
Complete the table below. Choose **ONE WORD AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000030005','41000000-0000-4000-8101-000000030001',5,12,13,'## Questions 12–13
Answer the questions below. Choose **NO MORE THAN THREE WORDS** from the passage for each answer.'),
('42000000-0000-4000-8101-000000030006','41000000-0000-4000-8101-000000030001',6,14,14,'## Question 14
Choose the correct letter, **A**, **B**, **C** or **D**.'),
('42000000-0000-4000-8101-000000040001','41000000-0000-4000-8101-000000040001',1,1,3,'## Questions 1–3
Do the following statements agree with the views of the writer? Choose **YES** if the statement agrees with the views of the writer, **NO** if it contradicts the views of the writer, or **NOT GIVEN** if it is impossible to say what the writer thinks about this.'),
('42000000-0000-4000-8101-000000040002','41000000-0000-4000-8101-000000040001',2,4,6,'## Questions 4–6
Match each statement with the correct researcher, **A**, **B** or **C**. You may use any letter more than once.'),
('42000000-0000-4000-8101-000000040003','41000000-0000-4000-8101-000000040001',3,7,8,'## Questions 7–8
The passage has seven paragraphs, **A–G**. Which paragraph contains the following information? Choose the correct letter, **A–G**.'),
('42000000-0000-4000-8101-000000040004','41000000-0000-4000-8101-000000040001',4,9,10,'## Questions 9–10
Label the diagram of a vertical farm tower. Write **ONE WORD** from the passage for each answer.'),
('42000000-0000-4000-8101-000000040005','41000000-0000-4000-8101-000000040001',5,11,12,'## Questions 11–12
Complete the summary below. Choose **NO MORE THAN TWO WORDS AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000040006','41000000-0000-4000-8101-000000040001',6,13,14,'## Questions 13–14
Choose the correct picture, **A**, **B**, **C** or **D**.'),
('42000000-0000-4000-8101-000000050001','41000000-0000-4000-8101-000000050001',1,1,3,'## Questions 1–3
The passage has seven paragraphs, **A–G**. Choose the correct heading for the paragraphs below from the list of headings.'),
('42000000-0000-4000-8101-000000050002','41000000-0000-4000-8101-000000050001',2,4,5,'## Questions 4–5
Complete each sentence with the correct ending, **A–F**, below.'),
('42000000-0000-4000-8101-000000050003','41000000-0000-4000-8101-000000050001',3,6,7,'## Questions 6–7
Complete the sentences below. Choose **ONE WORD ONLY** from the passage for each answer.'),
('42000000-0000-4000-8101-000000050004','41000000-0000-4000-8101-000000050001',4,8,9,'## Questions 8–9
Complete the table below. Choose **ONE WORD ONLY** from the passage for each answer.'),
('42000000-0000-4000-8101-000000050005','41000000-0000-4000-8101-000000050001',5,10,12,'## Questions 10–12
Complete the form below. Choose **ONE WORD AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000050006','41000000-0000-4000-8101-000000050001',6,13,13,'## Question 13
The flow chart below shows how a memory is made. Put the stages in the correct order.'),
('42000000-0000-4000-8101-000000050007','41000000-0000-4000-8101-000000050001',7,14,14,'## Question 14
Choose **TWO** letters, **A–E**.'),
('42000000-0000-4000-8101-000000060001','41000000-0000-4000-8101-000000060001',1,1,2,'## Questions 1–2
Do the following statements agree with the views of the writer? Choose **YES**, **NO** or **NOT GIVEN**.'),
('42000000-0000-4000-8101-000000060002','41000000-0000-4000-8101-000000060001',2,3,4,'## Questions 3–4
Match each statement with the correct person, **A**, **B** or **C**. You may use any letter more than once.'),
('42000000-0000-4000-8101-000000060003','41000000-0000-4000-8101-000000060001',3,5,6,'## Questions 5–6
Label the plan of the field station below. Write the correct letter, **A–F**, for each answer.'),
('42000000-0000-4000-8101-000000060004','41000000-0000-4000-8101-000000060001',4,7,8,'## Questions 7–8
Classify each seabird according to where it nests. Choose the correct letter, **A**, **B** or **C**.'),
('42000000-0000-4000-8101-000000060005','41000000-0000-4000-8101-000000060001',5,9,11,'## Questions 9–11
Complete the summary using the list of words, **A–H**, below. Write the correct word or letter.'),
('42000000-0000-4000-8101-000000060006','41000000-0000-4000-8101-000000060001',6,12,13,'## Questions 12–13
Complete the booking form below. Choose **ONE WORD AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000060007','41000000-0000-4000-8101-000000060001',7,14,14,'## Question 14
Choose the correct picture, **A**, **B**, **C** or **D**.'),
('42000000-0000-4000-8101-000000070001','41000000-0000-4000-8101-000000070001',1,1,5,'## Questions 1–5
Do the following statements agree with the information in Reading Passage 1? Choose **TRUE**, **FALSE** or **NOT GIVEN**.'),
('42000000-0000-4000-8101-000000070002','41000000-0000-4000-8101-000000070001',2,6,9,'## Questions 6–9
Complete the sentences below. Choose **NO MORE THAN TWO WORDS AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000070003','41000000-0000-4000-8101-000000070001',3,10,13,'## Questions 10–13
Answer the questions below. Choose **NO MORE THAN THREE WORDS AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000070004','41000000-0000-4000-8101-000000070002',1,14,18,'## Questions 14–18
Reading Passage 2 has seven paragraphs, **A–G**. Which paragraph contains the following information? Choose the correct letter, **A–G**.'),
('42000000-0000-4000-8101-000000070005','41000000-0000-4000-8101-000000070002',2,19,22,'## Questions 19–22
Complete the sentences below. Choose **NO MORE THAN TWO WORDS AND/OR A NUMBER** from the passage for each answer.'),
('42000000-0000-4000-8101-000000070006','41000000-0000-4000-8101-000000070002',3,23,26,'## Questions 23–26
Choose the correct letter, **A**, **B**, **C** or **D**.'),
('42000000-0000-4000-8101-000000070007','41000000-0000-4000-8101-000000070003',1,27,29,'## Questions 27–29
Reading Passage 3 has seven paragraphs, **A–G**. Choose the correct heading for the paragraphs below from the list of headings.'),
('42000000-0000-4000-8101-000000070008','41000000-0000-4000-8101-000000070003',2,30,34,'## Questions 30–34
Do the following statements agree with the views of the writer in Reading Passage 3? Choose **YES**, **NO** or **NOT GIVEN**.'),
('42000000-0000-4000-8101-000000070009','41000000-0000-4000-8101-000000070003',3,35,38,'## Questions 35–38
Match each statement with the correct person, **A–D**. You may use any letter more than once.'),
('42000000-0000-4000-8101-000000070010','41000000-0000-4000-8101-000000070003',4,39,40,'## Questions 39–40
Choose the correct letter, **A**, **B**, **C** or **D**.')
ON CONFLICT ("Id") DO UPDATE SET
  "SectionId" = EXCLUDED."SectionId",
  "Idx" = EXCLUDED."Idx",
  "StartIdx" = EXCLUDED."StartIdx",
  "EndIdx" = EXCLUDED."EndIdx",
  "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id","SectionId","GroupId","Idx","Type","Skill","Difficulty","PromptMd","ExplanationMd","ImageUrl","BlankAcceptTexts","MatchPairs","OrderCorrects","ShortAnswerAcceptTexts","WordList","KcTag") VALUES
('43000000-0000-4000-8101-000000010001','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010001',1,'TRUE_FALSE_NOT_GIVEN','READING',1,'The first Hive Together hives were placed on the roof of a hospital.','Paragraph A says the first six hives went on the roof of the central library, not a hospital.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000010002','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010001',2,'TRUE_FALSE_NOT_GIVEN','READING',1,'City bees can start looking for nectar earlier in spring than bees in the countryside.','Paragraph B: cities are about two degrees warmer, so bees ''can start collecting nectar earlier in spring''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000010003','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010001',3,'TRUE_FALSE_NOT_GIVEN','READING',2,'Most of the honey made in the city is sold to local restaurants.','Paragraph E says honey is sold at the Saturday market, but nothing is said about restaurants or about where ''most'' of it goes.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000010004','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010002',4,'MULTIPLE_CHOICE_SINGLE','READING',1,'According to the writer, why can city bees find food for more of the year?','Paragraph B: parks, gardens and street trees give food in almost every month, while a field of oilseed rape flowers only for a few weeks.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single'),
('43000000-0000-4000-8101-000000010005','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010002',5,'MULTIPLE_CHOICE_SINGLE','READING',2,'What did the researchers at Brindle University find?','Paragraph F: ''in areas with very many hives, wild bees visited fewer flowers''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single'),
('43000000-0000-4000-8101-000000010006','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010003',6,'SENTENCE_COMPLETION','READING',1,'In spring, volunteers check each hive every week for signs of [1].','Paragraph D: ''to look for signs of swarming''.',NULL,'{"1": ["swarming"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000010007','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010003',7,'SENTENCE_COMPLETION','READING',1,'In a good year, one hive can produce about [1] kilograms of honey.','Paragraph D: ''around twenty kilograms in a good year''.',NULL,'{"1": ["20", "twenty"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000010008','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010003',8,'SENTENCE_COMPLETION','READING',1,'In autumn, beekeepers make the hive entrance smaller so that [1] cannot get inside.','Paragraph D: ''so that wasps cannot get in''.',NULL,'{"1": ["wasps"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000010009','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010004',9,'SHORT_ANSWER','READING',1,'What do bees need to be given close to the hives on very hot days?','Paragraph C: beekeepers place ''shallow dishes of water'' near the hives.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],ARRAY['water','dishes of water','shallow dishes of water','a litre of water']::text[],NULL::text[],'qtype.short_answer'),
('43000000-0000-4000-8101-000000010010','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010004',10,'SHORT_ANSWER','READING',1,'Which type of street tree is mentioned as a good source of food?','Paragraph B names ''flowering street trees, especially lime trees''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],ARRAY['lime','lime trees','lime tree']::text[],NULL::text[],'qtype.short_answer'),
('43000000-0000-4000-8101-000000010011','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010005',11,'MATCHING_ENDINGS','READING',2,'1. Hive Together sells honey in small jars that','Paragraph E: ''Each jar carries a label giving the name of the district where the bees live.''',NULL,NULL::jsonb,'{"1": ["B", "carry the name of the district where the bees live."]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_endings'),
('43000000-0000-4000-8101-000000010012','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010005',12,'MATCHING_ENDINGS','READING',2,'1. Hive Together limits the number of hives in each area so that','Paragraph F: the group limits hives ''so that wild bees still have enough flowers to visit''.',NULL,NULL::jsonb,'{"1": ["A", "wild bees still have enough flowers to visit."]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_endings'),
('43000000-0000-4000-8101-000000010013','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010006',13,'NOTE_COMPLETION','READING',2,'**Winter:** leave the hive alone; the bees form a [1] around the queen to keep her warm.','Paragraph D: ''The bees form a tight ball, called a cluster, around the queen''.',NULL,'{"1": ["cluster"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.note_completion'),
('43000000-0000-4000-8101-000000010014','41000000-0000-4000-8101-000000010001','42000000-0000-4000-8101-000000010006',14,'NOTE_COMPLETION','READING',1,'**Future plan:** double the number of hives by [1], but only where there is enough food.','Paragraph G: ''double the number of hives by 2030''.',NULL,'{"1": ["2030"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.note_completion'),
('43000000-0000-4000-8101-000000020001','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020001',1,'MATCHING_INFORMATION','READING',2,'1. a comparison of two ways of collecting used bottles','Paragraph F compares deposit schemes with public bins.',NULL,NULL::jsonb,'{"1": ["F", "Paragraph F"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000020002','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020001',2,'MATCHING_INFORMATION','READING',2,'1. a reason why some types of glass cannot be mixed with bottles','Paragraph E explains that ovenware, windows and light bulbs melt differently and can leave stones in bottles.',NULL,NULL::jsonb,'{"1": ["E", "Paragraph E"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000020003','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020001',3,'MATCHING_INFORMATION','READING',2,'1. the heat needed to melt the glass for new bottles','Paragraph D: the furnace is heated to about 1,500 degrees Celsius.',NULL,NULL::jsonb,'{"1": ["D", "Paragraph D"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000020004','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020002',4,'FLOW_CHART','READING',3,'Put the stages of recycling a glass bottle in the correct order, from first to last.','Paragraphs B–D: collection, crushing into cullet, optical colour sorting, melting at about 1,500 degrees, blowing in moulds, then slow cooling in the lehr.',NULL,NULL::jsonb,NULL::jsonb,ARRAY['collect-the-used-bottles','crush-the-glass-into-cullet','sort-the-cullet-by-colour','melt-the-cullet-in-a-furnace','blow-the-glass-into-moulds','cool-the-bottles-slowly']::text[],NULL::text[],NULL::text[],'qtype.flow_chart'),
('43000000-0000-4000-8101-000000020005','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020003',5,'DIAGRAM_LABEL','READING',1,'Part **A** of the diagram is the [1].','Paragraph C: ''poured into a hopper at one end of the machine''.','/media/reading/glass-colour-sorter.svg','{"1": ["hopper"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.diagram_label'),
('43000000-0000-4000-8101-000000020006','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020003',6,'DIAGRAM_LABEL','READING',1,'Part **C** of the diagram is the [1].','Paragraph C: ''As each fragment passes beneath a camera''.','/media/reading/glass-colour-sorter.svg','{"1": ["camera"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.diagram_label'),
('43000000-0000-4000-8101-000000020007','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020003',7,'DIAGRAM_LABEL','READING',2,'Part **D** of the diagram is made up of small [1] of compressed air.','Paragraph C: ''Small jets of compressed air are fitted at the end of the belt.''','/media/reading/glass-colour-sorter.svg','{"1": ["jets", "air jets"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.diagram_label'),
('43000000-0000-4000-8101-000000020008','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020004',8,'NOTE_COMPLETION','READING',1,'**Why recycle glass?** Recycled glass melts at a [1] temperature than raw materials, which saves energy.','Paragraph A: crushed glass ''melts at a lower temperature''.',NULL,'{"1": ["lower"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.note_completion'),
('43000000-0000-4000-8101-000000020009','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020004',9,'NOTE_COMPLETION','READING',1,'**After crushing:** [1] remove any remaining steel from the cullet.','Paragraph B: ''Magnets lift out any remaining steel''.',NULL,'{"1": ["magnets"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.note_completion'),
('43000000-0000-4000-8101-000000020010','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020004',10,'NOTE_COMPLETION','READING',2,'**Cooling:** bottles go through an oven called an annealing [1] so that they do not crack.','Paragraph D: ''an annealing lehr, a step that stops them from cracking''.',NULL,'{"1": ["lehr"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.note_completion'),
('43000000-0000-4000-8101-000000020011','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020005',11,'MULTIPLE_CHOICE_MULTIPLE','READING',3,'Which TWO things can reduce the quality or the amount of recycled glass, according to the passage?','Paragraph B explains the colour problem; Paragraph G says some containers are broken, buried or kept as ornaments.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_multiple'),
('43000000-0000-4000-8101-000000020012','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020006',12,'TRUE_FALSE_NOT_GIVEN','READING',2,'Countries with deposit schemes usually recover more bottles than countries that rely on public bins.','Paragraph F: more than nine in ten bottles against fewer than seven in ten.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000020013','41000000-0000-4000-8101-000000020001','42000000-0000-4000-8101-000000020006',13,'TRUE_FALSE_NOT_GIVEN','READING',3,'Optical sorting machines are cheaper to run than the older method of sorting by hand.','The passage never compares the cost of machines with hand sorting.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000030001','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030001',1,'MATCHING_HEADING','READING',2,'1. Paragraph A','Paragraph A describes a fishing settlement getting its first wooden quay, built by an abbot in the 1290s.',NULL,NULL::jsonb,'{"1": ["ii", "How a small fishing settlement acquired its first quay"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000030002','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030001',2,'MATCHING_HEADING','READING',3,'1. Paragraph D','Paragraph D: the railway and larger steamships, plus silting, ended the harbour''s prosperity.',NULL,NULL::jsonb,'{"1": ["iii", "A decline caused by new transport and changing ships"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000030003','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030001',3,'MATCHING_HEADING','READING',3,'1. Paragraph F','Paragraph F: divers found the oak remains of the original quay under the mud in 1996.',NULL,NULL::jsonb,'{"1": ["v", "Evidence beneath the water comes to light"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000030004','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030002',4,'MAP_LABEL','READING',2,'The Customs House: [1]','Paragraph C places the Customs House at the far eastern end of Quay Street, beside the longer jetty.','/media/reading/marlow-quay-map.svg','{"1": ["E", "e"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.map_label'),
('43000000-0000-4000-8101-000000030005','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030002',5,'MAP_LABEL','READING',2,'The rope walk: [1]','Paragraph C: the rope walk was in the far north-western corner, above Mill Row.','/media/reading/marlow-quay-map.svg','{"1": ["A", "a"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.map_label'),
('43000000-0000-4000-8101-000000030006','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030002',6,'MAP_LABEL','READING',3,'The fish market: [1]','Paragraph C: on the western side of Church Lane, the first building south of Mill Row.','/media/reading/marlow-quay-map.svg','{"1": ["C", "c"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.map_label'),
('43000000-0000-4000-8101-000000030007','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030003',7,'CLASSIFICATION','READING',2,'1. The lower walls of the salt warehouse','Paragraph A: the warehouse''s lower walls date from the 1390s.',NULL,NULL::jsonb,'{"1": ["A", "Medieval period (before 1500)"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.classification'),
('43000000-0000-4000-8101-000000030008','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030003',8,'CLASSIFICATION','READING',2,'1. The harbour master''s house','Paragraph B: built in 1775, in the eighteenth century.',NULL,NULL::jsonb,'{"1": ["B", "Georgian period (1714–1830)"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.classification'),
('43000000-0000-4000-8101-000000030009','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030003',9,'CLASSIFICATION','READING',2,'1. The iron lighthouse','Paragraph E: the lighthouse was erected in 1865.',NULL,NULL::jsonb,'{"1": ["C", "Victorian period (1837–1901)"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.classification'),
('43000000-0000-4000-8101-000000030010','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030004',10,'TABLE_COMPLETION','READING',2,'| Year | Event | Detail |
| --- | --- | --- |
| 1996 | Underwater survey | Divers found the remains of the original wooden [1] |','Paragraph F: ''the oak remains of the original wooden quay''.',NULL,'{"1": ["quay"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.table_completion'),
('43000000-0000-4000-8101-000000030011','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030004',11,'TABLE_COMPLETION','READING',2,'| Year | Event | Detail |
| --- | --- | --- |
| 2012 | Heritage trail | A walking route with [1] information boards opened |','Paragraph F: ''a walking route with twelve information boards''.',NULL,'{"1": ["12", "twelve"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.table_completion'),
('43000000-0000-4000-8101-000000030012','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030005',12,'SHORT_ANSWER','READING',1,'What did the abbot''s monks produce on the marshes?','Paragraph A: ''the salt that his monks produced on the nearby marshes''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],ARRAY['salt']::text[],NULL::text[],'qtype.short_answer'),
('43000000-0000-4000-8101-000000030013','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030005',13,'SHORT_ANSWER','READING',2,'What problem in the river prevented larger ships from entering the harbour?','Paragraph D: the river ''had begun to silt up''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],ARRAY['silting','silt','silting up','silted up','the river had begun to silt up']::text[],NULL::text[],'qtype.short_answer'),
('43000000-0000-4000-8101-000000030014','41000000-0000-4000-8101-000000030001','42000000-0000-4000-8101-000000030006',14,'MULTIPLE_CHOICE_SINGLE','READING',3,'What does the Marlow Quay Society believe about the future of the harbour?','Paragraph G: a harbour that is only a museum is ''half dead''; the society wants to keep working boats.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single'),
('43000000-0000-4000-8101-000000040001','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040001',1,'YES_NO_NOT_GIVEN','READING',2,'Vertical farms are likely to replace field farming within a few decades.','Paragraph F: ''The claim that vertical farms will replace field agriculture is simply unrealistic.''',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000040002','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040001',2,'YES_NO_NOT_GIVEN','READING',2,'Cheaper renewable electricity could improve the economics of vertical farming.','Paragraph F: salad crops look much better ''especially if farms are powered by wind and solar electricity, whose cost has fallen steadily''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000040003','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040001',3,'YES_NO_NOT_GIVEN','READING',3,'Hydroponic lettuce tastes better than lettuce grown in soil.','The writer never gives an opinion about the taste of hydroponic lettuce; Dr Raman only says taste is ''more complicated''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000040004','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040002',4,'MATCHING_FEATURES','READING',2,'1. Saving water is a good enough reason to use the technology in dry regions.','Paragraph C: Dr Calloway regards the water saving ''as reason enough to adopt the technology in dry regions''.',NULL,NULL::jsonb,'{"1": ["A", "Dr Ines Calloway"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000040005','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040002',5,'MATCHING_FEATURES','READING',2,'1. Only high-value crops can make a profit in a vertical farm.','Paragraph D: Professor Lindqvist says ''only high-value crops can make a profit''.',NULL,NULL::jsonb,'{"1": ["B", "Professor Marcus Lindqvist"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000040006','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040002',6,'MATCHING_FEATURES','READING',2,'1. Indoor-grown leaves can be as nutritious as field-grown ones.','Paragraph E: Dr Raman found the indoor crop ''can be as nutritious as the outdoor one''.',NULL,NULL::jsonb,'{"1": ["C", "Dr Priya Raman"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000040007','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040003',7,'MATCHING_INFORMATION','READING',2,'1. a suggestion for using small farming units in public buildings','Paragraph E: small units in schools and hospitals.',NULL,NULL::jsonb,'{"1": ["E", "Paragraph E"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000040008','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040003',8,'MATCHING_INFORMATION','READING',2,'1. a description of how crops are watered and monitored without human checks','Paragraph B: the pump, sensors and computer.',NULL,NULL::jsonb,'{"1": ["B", "Paragraph B"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000040009','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040004',9,'DIAGRAM_LABEL','READING',1,'Part **C** of the diagram is the [1] that stores the nutrient solution.','Paragraph B: ''A tank at the base of the tower stores this solution''.','/media/reading/vertical-farm-tower.svg','{"1": ["tank"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.diagram_label'),
('43000000-0000-4000-8101-000000040010','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040004',10,'DIAGRAM_LABEL','READING',2,'Part **E** of the diagram is one of several [1] that measure conditions among the plants.','Paragraph B: ''Sensors placed among the plants measure temperature, humidity and the strength of the solution''.','/media/reading/vertical-farm-tower.svg','{"1": ["sensors", "sensor"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.diagram_label'),
('43000000-0000-4000-8101-000000040011','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040005',11,'SUMMARY_COMPLETION','READING',1,'Because water is recycled, a vertical farm can use up to [1] per cent less water than a field.','Paragraph C: ''up to ninety-five per cent less water''.',NULL,'{"1": ["95", "ninety-five", "ninety five"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000040012','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040005',12,'SUMMARY_COMPLETION','READING',2,'A tower can stand beside a supermarket, so the cost and pollution of [1] are reduced.','Paragraph C: ''the cost and pollution of transport are also cut''.',NULL,'{"1": ["transport"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000040013','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040006',13,'MULTIPLE_CHOICE_SINGLE_IMAGE','READING',3,'Which graph shows the energy use of the trial farm in the Netherlands described in Paragraph D?','Paragraph D: use was low from morning until late afternoon, then climbed sharply in the evening — graph D.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.multiple_choice_single_image'),
('43000000-0000-4000-8101-000000040014','41000000-0000-4000-8101-000000040001','42000000-0000-4000-8101-000000040006',14,'MULTIPLE_CHOICE_SINGLE_IMAGE','READING',2,'Which tray arrangement gave the most even light in the German trial?','Paragraph G: ''The ring design gave the most even light to every plant'' — picture C.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.multiple_choice_single_image'),
('43000000-0000-4000-8101-000000050001','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050001',1,'MATCHING_HEADING','READING',3,'1. Paragraph A','Paragraph A contrasts the old view of sleep as passive with the new view that it is intensely active.',NULL,NULL::jsonb,'{"1": ["v", "A change in how scientists view sleeping"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000050002','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050001',2,'MATCHING_HEADING','READING',3,'1. Paragraph E','Paragraph E explains how the hippocampus and cortex turn experiences into permanent memories.',NULL,NULL::jsonb,'{"1": ["ii", "How the brain turns experience into lasting memory"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000050003','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050001',3,'MATCHING_HEADING','READING',3,'1. Paragraph F','Paragraph F lists three reasons why critics doubt the findings apply in everyday life.',NULL,NULL::jsonb,'{"1": ["iii", "Reasons to doubt that the evidence applies in everyday life"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000050004','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050002',4,'MATCHING_ENDINGS','READING',3,'1. Slow-wave sleep dominates early in the night, whereas','Paragraph B: REM periods ''become steadily longer towards the morning''.',NULL,NULL::jsonb,'{"1": ["A", "REM periods become longer towards the morning."]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_endings'),
('43000000-0000-4000-8101-000000050005','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050002',5,'MATCHING_ENDINGS','READING',3,'1. Some critics doubt that the findings apply to everyday learning because','Paragraph F: lists of unrelated word pairs are ''very unlike the rich material that students actually learn''.',NULL,NULL::jsonb,'{"1": ["B", "the volunteers learned unrelated word pairs rather than real study material."]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_endings'),
('43000000-0000-4000-8101-000000050006','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050003',6,'SENTENCE_COMPLETION','READING',2,'The volunteers who stayed awake watched films and played [1] under supervision.','Paragraph C: ''watching films and playing games''.',NULL,'{"1": ["games"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000050007','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050003',7,'SENTENCE_COMPLETION','READING',2,'A week later, the memories of the volunteers who had slept showed much less [1].','Paragraph D: ''the memories of the sleepers showed much less decay''.',NULL,'{"1": ["decay"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000050008','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050004',8,'TABLE_COMPLETION','READING',2,'| Stage | Brain activity | Typical timing |
| --- | --- | --- |
| Slow-wave sleep | Large, slow [1] of electrical activity | Early in the night |','Paragraph B: ''large, slow waves of electrical activity''.',NULL,'{"1": ["waves"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.table_completion'),
('43000000-0000-4000-8101-000000050009','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050004',9,'TABLE_COMPLETION','READING',2,'| Stage | Brain activity | Typical timing |
| --- | --- | --- |
| REM sleep | Activity like waking, with darting [1] | Longer towards the morning |','Paragraph B: ''the eyes dart beneath closed lids''.',NULL,'{"1": ["eyes"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.table_completion'),
('43000000-0000-4000-8101-000000050010','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050005',10,'FORM_COMPLETION','READING',1,'**Harlow Institute: study record form**

Number of volunteers: [1]','Paragraph C: ''forty-eight volunteers''.',NULL,'{"1": ["48", "forty-eight", "forty eight"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.form_completion'),
('43000000-0000-4000-8101-000000050011','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050005',11,'FORM_COMPLETION','READING',2,'**Harlow Institute: study record form**

Age range of volunteers: [1]','Paragraph C: ''aged between eighteen and twenty-five''.',NULL,'{"1": ["18 to 25", "18-25", "18 - 25", "eighteen to twenty-five", "18–25"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.form_completion'),
('43000000-0000-4000-8101-000000050012','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050005',12,'FORM_COMPLETION','READING',1,'**Harlow Institute: study record form**

Number of word pairs learned: [1]','Paragraph C: ''a list of forty pairs of unrelated words''.',NULL,'{"1": ["40", "forty"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.form_completion'),
('43000000-0000-4000-8101-000000050013','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050006',13,'FLOW_CHART','READING',3,'Put the stages of memory consolidation in the correct order, from first to last.','Paragraph E gives the sequence: temporary storage in the hippocampus, replay during slow-wave sleep, transfer to the cortex, then REM linking.',NULL,NULL::jsonb,NULL::jsonb,ARRAY['new-experiences-are-stored-in-the-hippocampus','the-hippocampus-replays-activity-in-slow-wave-sleep','replays-pass-to-the-cortex','rem-sleep-links-new-and-existing-knowledge']::text[],NULL::text[],NULL::text[],'qtype.flow_chart'),
('43000000-0000-4000-8101-000000050014','41000000-0000-4000-8101-000000050001','42000000-0000-4000-8101-000000050007',14,'MULTIPLE_CHOICE_MULTIPLE','READING',3,'Which TWO criticisms of the Harlow study are mentioned in the passage?','Paragraph F says the volunteers were all young and healthy, and that stress from staying awake can damage memory.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_multiple'),
('43000000-0000-4000-8101-000000060001','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060001',1,'YES_NO_NOT_GIVEN','READING',2,'The puffin colony is now larger than it was in 1998.','Paragraph A: the colony ''is not yet as large as it was in 1998, but it is close''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000060002','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060001',2,'YES_NO_NOT_GIVEN','READING',3,'The rat-removal programme was a worthwhile use of money.','Paragraph G: the writer believes it ''was money well spent''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000060003','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060002',3,'MATCHING_FEATURES','READING',2,'1. The fall in numbers was caused mainly by rats eating eggs and chicks.','Paragraph B: Dr Falk blames the rats from the wrecked boat.',NULL,NULL::jsonb,'{"1": ["A", "Dr Nora Falk"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000060004','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060002',4,'MATCHING_FEATURES','READING',3,'1. The recovery needed both rat removal and fishing limits.','Paragraph C: Callum Rae thinks ''both measures were needed''.',NULL,NULL::jsonb,'{"1": ["C", "Callum Rae"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000060005','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060003',5,'MAP_LABEL','READING',2,'The bunkhouse: [1]','Paragraph D: the bunkhouse is on the north side of the path, after the boat store.','/media/reading/skerry-field-station-map.svg','{"1": ["B", "b"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.map_label'),
('43000000-0000-4000-8101-000000060006','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060003',6,'MAP_LABEL','READING',2,'The observation hide: [1]','Paragraph D: the path ends at an observation hide on the north-eastern cliff.','/media/reading/skerry-field-station-map.svg','{"1": ["E", "e"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.map_label'),
('43000000-0000-4000-8101-000000060007','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060004',7,'CLASSIFICATION','READING',2,'1. Guillemot','Paragraph E: guillemots lay their egg on narrow ledges on the sea cliffs.',NULL,NULL::jsonb,'{"1": ["A", "Nests on cliff ledges"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.classification'),
('43000000-0000-4000-8101-000000060008','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060004',8,'CLASSIFICATION','READING',3,'1. Razorbill','Paragraph E: razorbills prefer crevices among the boulders at the foot of the cliffs.',NULL,NULL::jsonb,'{"1": ["C", "Nests among boulders"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.classification'),
('43000000-0000-4000-8101-000000060009','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060005',9,'SUMMARY_COMPLETION','READING',2,'Observers cannot simply count flying birds, because the adults spend most of the day far out at [1].','Paragraph F: ''The adults spend most of the day far out at sea''.',NULL,'{"1": ["B", "sea"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],ARRAY['A. pole','B. sea','C. occupied','D. cliffs','E. empty','F. wire','G. season','H. count']::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000060010','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060005',10,'SUMMARY_COMPLETION','READING',2,'A small camera on a flexible [1] is pushed into each burrow.','Paragraph F: ''A small camera mounted on a flexible pole''.',NULL,'{"1": ["A", "pole"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],ARRAY['A. pole','B. sea','C. occupied','D. cliffs','E. empty','F. wire','G. season','H. count']::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000060011','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060005',11,'SUMMARY_COMPLETION','READING',2,'Any burrow that holds an egg or a chick is recorded as [1].','Paragraph F: ''any burrow that holds an egg or a chick is recorded as occupied''.',NULL,'{"1": ["C", "occupied"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],ARRAY['A. pole','B. sea','C. occupied','D. cliffs','E. empty','F. wire','G. season','H. count']::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000060012','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060006',12,'FORM_COMPLETION','READING',1,'**Skerry Island visitor booking form**

Maximum number of guests on the island at one time: [1]','Paragraph G: ''A maximum of twelve guests may stay on the island at any time''.',NULL,'{"1": ["12", "twelve"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.form_completion'),
('43000000-0000-4000-8101-000000060013','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060006',13,'FORM_COMPLETION','READING',1,'**Skerry Island visitor booking form**

Maximum length of stay: [1] nights','Paragraph G: ''no one may stay for more than three nights''.',NULL,'{"1": ["3", "three"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.form_completion'),
('43000000-0000-4000-8101-000000060014','41000000-0000-4000-8101-000000060001','42000000-0000-4000-8101-000000060007',14,'MULTIPLE_CHOICE_SINGLE_IMAGE','READING',3,'Which chart shows the number of puffin pairs counted in 1998, 2008, 2018 and 2023?','Paragraph A: about 4,200, 2,600, 2,500 and 4,000 pairs: high, low, low, high — chart D.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.multiple_choice_single_image'),
('43000000-0000-4000-8101-000000070001','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070001',1,'TRUE_FALSE_NOT_GIVEN','READING',1,'Beavers disappeared from Britain because they were hunted.','Paragraph A: ''the animal had been hunted to extinction''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000070002','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070001',2,'TRUE_FALSE_NOT_GIVEN','READING',1,'The Tarn Valley project began with a single beaver family.','Paragraph A: the Trust released ''two beaver families''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000070003','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070001',3,'TRUE_FALSE_NOT_GIVEN','READING',2,'Beaver ponds reduce the amount of sediment that reaches the river.','Paragraph C: ''The ponds also trap sediment that would otherwise wash into the river''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000070004','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070001',4,'TRUE_FALSE_NOT_GIVEN','READING',3,'Fish numbers in the wetland have fallen since the beavers arrived.','Paragraph D says only that dams can block trout and that monitoring continues; nothing is said about numbers falling.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000070005','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070001',5,'TRUE_FALSE_NOT_GIVEN','READING',2,'All of the farmers in the valley support the project.','Paragraph E: ''several farmers in the valley remain firmly opposed''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.true_false_not_given'),
('43000000-0000-4000-8101-000000070006','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070002',6,'SENTENCE_COMPLETION','READING',1,'Beavers build their dams from branches, stones and [1].','Paragraph B: ''together with mud and stones''.',NULL,'{"1": ["mud"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000070007','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070002',7,'SENTENCE_COMPLETION','READING',1,'After the dams were built, flood peaks in Ashby fell by [1] per cent.','Paragraph C: ''flood peaks in Ashby fell by thirty per cent''.',NULL,'{"1": ["30", "thirty"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000070008','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070002',8,'SENTENCE_COMPLETION','READING',1,'The number of amphibian species in the wetland rose from three to [1].','Paragraph D: ''from three to six''.',NULL,'{"1": ["6", "six"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000070009','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070002',9,'SENTENCE_COMPLETION','READING',2,'Flow devices are [1] that pass through a dam and keep the pond at a safe level.','Paragraph E: ''flow devices, which are pipes that pass through a dam''.',NULL,'{"1": ["pipes"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.sentence_completion'),
('43000000-0000-4000-8101-000000070010','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070003',10,'SHORT_ANSWER','READING',1,'How many hectares was the fenced wetland?','Paragraph A: ''a fenced wetland of forty hectares''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],ARRAY['40','forty']::text[],NULL::text[],'qtype.short_answer'),
('43000000-0000-4000-8101-000000070011','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070003',11,'SHORT_ANSWER','READING',2,'How much does each flow device cost?','Paragraph E: ''Each device costs around £800''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],ARRAY['£800','800','800 pounds','eight hundred pounds']::text[],NULL::text[],'qtype.short_answer'),
('43000000-0000-4000-8101-000000070012','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070003',12,'SHORT_ANSWER','READING',1,'In which year was the survey of local people carried out?','Paragraph F: ''A survey of six hundred local people carried out in 2022''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],ARRAY['2022']::text[],NULL::text[],'qtype.short_answer'),
('43000000-0000-4000-8101-000000070013','41000000-0000-4000-8101-000000070001','42000000-0000-4000-8101-000000070003',13,'SHORT_ANSWER','READING',1,'In which year is the Government expected to announce its decision on wild releases?','Paragraph G: ''expected to announce its decision on wild releases in 2026''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],ARRAY['2026']::text[],NULL::text[],'qtype.short_answer'),
('43000000-0000-4000-8101-000000070014','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070004',14,'MATCHING_INFORMATION','READING',2,'1. a reference to a device that limited the length of speeches','Paragraph A: water clocks in Athenian law courts.',NULL,NULL::jsonb,'{"1": ["A", "Paragraph A"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000070015','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070004',15,'MATCHING_INFORMATION','READING',2,'1. a reason why a single time had to be adopted across a country','Paragraph E: railway timetables were almost impossible to write while towns used local time.',NULL,NULL::jsonb,'{"1": ["E", "Paragraph E"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000070016','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070004',16,'MATCHING_INFORMATION','READING',3,'1. an example of a scientist building on an earlier observation','Paragraph C: Huygens built the clock that Galileo''s observation had suggested.',NULL,NULL::jsonb,'{"1": ["C", "Paragraph C"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000070017','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070004',17,'MATCHING_INFORMATION','READING',2,'1. a description of an invention that made accurate navigation possible','Paragraph D: Harrison''s marine chronometer.',NULL,NULL::jsonb,'{"1": ["D", "Paragraph D"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000070018','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070004',18,'MATCHING_INFORMATION','READING',2,'1. the current official definition of the second','Paragraph G: 9,192,631,770 vibrations of a caesium atom.',NULL,NULL::jsonb,'{"1": ["G", "Paragraph G"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_information'),
('43000000-0000-4000-8101-000000070019','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070005',19,'SUMMARY_COMPLETION','READING',2,'The first mechanical clocks were built in [1] so that bells could be rung for prayer.','Paragraph B: ''European monasteries''.',NULL,'{"1": ["monasteries"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000070020','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070005',20,'SUMMARY_COMPLETION','READING',1,'These early clocks were driven by falling [1].','Paragraph B: ''driven by falling weights''.',NULL,'{"1": ["weights"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000070021','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070005',21,'SUMMARY_COMPLETION','READING',2,'A good early clock could lose as much as [1] minutes in a day.','Paragraph B: ''as much as thirty minutes in a day''.',NULL,'{"1": ["30", "thirty"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000070022','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070005',22,'SUMMARY_COMPLETION','READING',2,'Huygens''s pendulum clock reduced the daily error to about [1] seconds.','Paragraph C: ''about fifteen seconds a day''.',NULL,'{"1": ["15", "fifteen"]}'::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.summary_completion'),
('43000000-0000-4000-8101-000000070023','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070006',23,'MULTIPLE_CHOICE_SINGLE','READING',1,'What does the writer say about sundials?','Paragraph A: sundials ''do not work at night or on cloudy days''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single'),
('43000000-0000-4000-8101-000000070024','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070006',24,'MULTIPLE_CHOICE_SINGLE','READING',2,'Why were the railways important in the history of timekeeping?','Paragraph E: timetables were nearly impossible to write while each town kept its own time, so companies adopted a single standard time.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single'),
('43000000-0000-4000-8101-000000070025','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070006',25,'MULTIPLE_CHOICE_SINGLE','READING',2,'What was special about Harrison''s chronometer?','Paragraph D: it used springs instead of a pendulum and lost only about five seconds in eighty-one days at sea.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single'),
('43000000-0000-4000-8101-000000070026','41000000-0000-4000-8101-000000070002','42000000-0000-4000-8101-000000070006',26,'MULTIPLE_CHOICE_SINGLE','READING',3,'What is the writer''s main point in the final paragraph?','Paragraph G explains that satellite navigation depends on very precise clocks.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single'),
('43000000-0000-4000-8101-000000070027','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070007',27,'MATCHING_HEADING','READING',2,'1. Paragraph B','Paragraph B argues that tired people make mistakes and that wasted time can be cut, so fewer hours may give better work.',NULL,NULL::jsonb,'{"1": ["i", "Why working fewer hours may lead to better work"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000070028','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070007',28,'MATCHING_HEADING','READING',3,'1. Paragraph D','Paragraph D warns that nurses, teachers and shop workers may not gain, so benefits may not reach everyone.',NULL,NULL::jsonb,'{"1": ["ii", "A concern that the benefits will not reach everyone"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000070029','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070007',29,'MATCHING_HEADING','READING',3,'1. Paragraph F','Paragraph F explains that the effect on emissions is uncertain and ''unproven''.',NULL,NULL::jsonb,'{"1": ["iii", "A possible environmental advantage that is still uncertain"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_heading'),
('43000000-0000-4000-8101-000000070030','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070008',30,'YES_NO_NOT_GIVEN','READING',2,'The companies in the trial were probably keener on the idea than the average employer.','Paragraph G: they ''were almost certainly more enthusiastic about the idea than the average employer''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000070031','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070008',31,'YES_NO_NOT_GIVEN','READING',2,'A shorter working week is certain to benefit every kind of industry.','Paragraphs D and G: the writer says we do not yet know how it works in hospitals, schools and factories.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000070032','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070008',32,'YES_NO_NOT_GIVEN','READING',2,'The environmental benefit of fewer commuting days is guaranteed.','Paragraph F ends ''The environmental case, in other words, remains unproven.''',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000070033','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070008',33,'YES_NO_NOT_GIVEN','READING',3,'Employees'' own reports about their wellbeing should be treated with some caution.','Paragraph G: such reports ''are also subjective and should be treated with some caution''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000070034','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070008',34,'YES_NO_NOT_GIVEN','READING',3,'The four-day week will become the normal pattern in most countries by 2040.','The writer makes no prediction about 2040.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.yes_no_not_given'),
('43000000-0000-4000-8101-000000070035','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070009',35,'MATCHING_FEATURES','READING',2,'1. Staff took fewer days off sick after working hours were reduced.','Paragraph C: Ingrid Halvorsen reports sickness days fell by a third.',NULL,NULL::jsonb,'{"1": ["C", "Ingrid Halvorsen"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000070036','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070009',36,'MATCHING_FEATURES','READING',2,'1. Workers in public services may be unable to benefit from shorter weeks.','Paragraph D: Professor Okoye on nurses, teachers and shop assistants.',NULL,NULL::jsonb,'{"1": ["B", "Professor Samuel Okoye"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000070037','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070009',37,'MATCHING_FEATURES','READING',2,'1. Meetings are a major source of wasted time.','Paragraph B: Dr Brandt calls meetings ''the biggest culprit''.',NULL,NULL::jsonb,'{"1": ["A", "Dr Anneliese Brandt"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000070038','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070009',38,'MATCHING_FEATURES','READING',3,'1. The effect on travel emissions depends on how people spend their extra day.','Paragraph F: Dr Tanaka''s calculations.',NULL,NULL::jsonb,'{"1": ["D", "Dr Mei Tanaka"]}'::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.matching_features'),
('43000000-0000-4000-8101-000000070039','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070010',39,'MULTIPLE_CHOICE_SINGLE','READING',2,'What is the writer''s overall attitude to the four-day week?','Paragraph G: the evidence is ''encouraging but not conclusive''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single'),
('43000000-0000-4000-8101-000000070040','41000000-0000-4000-8101-000000070003','42000000-0000-4000-8101-000000070010',40,'MULTIPLE_CHOICE_SINGLE','READING',2,'What does the writer conclude about the evidence from the trial?','Paragraph G: ''the evidence is encouraging but not conclusive''.',NULL,NULL::jsonb,NULL::jsonb,NULL::text[],NULL::text[],NULL::text[],'qtype.mcq_single')
ON CONFLICT ("Id") DO UPDATE SET
  "SectionId" = EXCLUDED."SectionId",
  "GroupId" = EXCLUDED."GroupId",
  "Idx" = EXCLUDED."Idx",
  "Type" = EXCLUDED."Type",
  "Skill" = EXCLUDED."Skill",
  "Difficulty" = EXCLUDED."Difficulty",
  "PromptMd" = EXCLUDED."PromptMd",
  "ExplanationMd" = EXCLUDED."ExplanationMd",
  "ImageUrl" = EXCLUDED."ImageUrl",
  "BlankAcceptTexts" = EXCLUDED."BlankAcceptTexts",
  "MatchPairs" = EXCLUDED."MatchPairs",
  "OrderCorrects" = EXCLUDED."OrderCorrects",
  "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts",
  "WordList" = EXCLUDED."WordList",
  "KcTag" = EXCLUDED."KcTag";

INSERT INTO exam_options ("Id","QuestionId","Idx","ContentMd","IsCorrect","ImageUrl","AltText") VALUES
('44000000-0000-4000-8101-000000010001','43000000-0000-4000-8101-000000010001',1,'TRUE',false,NULL,NULL),
('44000000-0000-4000-8101-000000010002','43000000-0000-4000-8101-000000010001',2,'FALSE',true,NULL,NULL),
('44000000-0000-4000-8101-000000010003','43000000-0000-4000-8101-000000010001',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000010004','43000000-0000-4000-8101-000000010002',1,'TRUE',true,NULL,NULL),
('44000000-0000-4000-8101-000000010005','43000000-0000-4000-8101-000000010002',2,'FALSE',false,NULL,NULL),
('44000000-0000-4000-8101-000000010006','43000000-0000-4000-8101-000000010002',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000010007','43000000-0000-4000-8101-000000010003',1,'TRUE',false,NULL,NULL),
('44000000-0000-4000-8101-000000010008','43000000-0000-4000-8101-000000010003',2,'FALSE',false,NULL,NULL),
('44000000-0000-4000-8101-000000010009','43000000-0000-4000-8101-000000010003',3,'NOT GIVEN',true,NULL,NULL),
('44000000-0000-4000-8101-000000010010','43000000-0000-4000-8101-000000010004',1,'The air in cities is cleaner than in the countryside.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010011','43000000-0000-4000-8101-000000010004',2,'Different plants flower at different times in towns and parks.',true,NULL,NULL),
('44000000-0000-4000-8101-000000010012','43000000-0000-4000-8101-000000010004',3,'City residents put out food for the bees.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010013','43000000-0000-4000-8101-000000010004',4,'Farms in cities grow oilseed rape all year round.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010014','43000000-0000-4000-8101-000000010005',1,'Wild bees visited fewer flowers where there were many hives.',true,NULL,NULL),
('44000000-0000-4000-8101-000000010015','43000000-0000-4000-8101-000000010005',2,'Honeybees avoid places where wild bees live.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010016','43000000-0000-4000-8101-000000010005',3,'Wild bees make more honey than honeybees.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010017','43000000-0000-4000-8101-000000010005',4,'Parks have fewer flowers than gardens.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010018','43000000-0000-4000-8101-000000010011',1,'A. wild bees still have enough flowers to visit.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010019','43000000-0000-4000-8101-000000010011',2,'B. carry the name of the district where the bees live.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010020','43000000-0000-4000-8101-000000010011',3,'C. children can open and inspect every week.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010021','43000000-0000-4000-8101-000000010011',4,'D. the bees can use to stay warm in winter.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010022','43000000-0000-4000-8101-000000010011',5,'E. customers can buy at a lower price.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010023','43000000-0000-4000-8101-000000010011',6,'F. beekeepers can move more easily.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010024','43000000-0000-4000-8101-000000010012',1,'A. wild bees still have enough flowers to visit.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010025','43000000-0000-4000-8101-000000010012',2,'B. carry the name of the district where the bees live.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010026','43000000-0000-4000-8101-000000010012',3,'C. children can open and inspect every week.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010027','43000000-0000-4000-8101-000000010012',4,'D. the bees can use to stay warm in winter.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010028','43000000-0000-4000-8101-000000010012',5,'E. customers can buy at a lower price.',false,NULL,NULL),
('44000000-0000-4000-8101-000000010029','43000000-0000-4000-8101-000000010012',6,'F. beekeepers can move more easily.',false,NULL,NULL),
('44000000-0000-4000-8101-000000020001','43000000-0000-4000-8101-000000020001',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000020002','43000000-0000-4000-8101-000000020001',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000020003','43000000-0000-4000-8101-000000020001',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000020004','43000000-0000-4000-8101-000000020001',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000020005','43000000-0000-4000-8101-000000020001',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000020006','43000000-0000-4000-8101-000000020001',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000020007','43000000-0000-4000-8101-000000020001',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000020008','43000000-0000-4000-8101-000000020002',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000020009','43000000-0000-4000-8101-000000020002',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000020010','43000000-0000-4000-8101-000000020002',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000020011','43000000-0000-4000-8101-000000020002',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000020012','43000000-0000-4000-8101-000000020002',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000020013','43000000-0000-4000-8101-000000020002',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000020014','43000000-0000-4000-8101-000000020002',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000020015','43000000-0000-4000-8101-000000020003',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000020016','43000000-0000-4000-8101-000000020003',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000020017','43000000-0000-4000-8101-000000020003',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000020018','43000000-0000-4000-8101-000000020003',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000020019','43000000-0000-4000-8101-000000020003',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000020020','43000000-0000-4000-8101-000000020003',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000020021','43000000-0000-4000-8101-000000020003',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000020022','43000000-0000-4000-8101-000000020011',1,'Different colours of glass can spoil a batch.',true,NULL,NULL),
('44000000-0000-4000-8101-000000020023','43000000-0000-4000-8101-000000020011',2,'Lorries cannot carry crushed glass.',false,NULL,NULL),
('44000000-0000-4000-8101-000000020024','43000000-0000-4000-8101-000000020011',3,'Some glass is broken, buried or kept.',true,NULL,NULL),
('44000000-0000-4000-8101-000000020025','43000000-0000-4000-8101-000000020011',4,'Furnaces cannot use recycled glass.',false,NULL,NULL),
('44000000-0000-4000-8101-000000020026','43000000-0000-4000-8101-000000020011',5,'Bottles are too heavy for shops to store.',false,NULL,NULL),
('44000000-0000-4000-8101-000000020027','43000000-0000-4000-8101-000000020012',1,'TRUE',true,NULL,NULL),
('44000000-0000-4000-8101-000000020028','43000000-0000-4000-8101-000000020012',2,'FALSE',false,NULL,NULL),
('44000000-0000-4000-8101-000000020029','43000000-0000-4000-8101-000000020012',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000020030','43000000-0000-4000-8101-000000020013',1,'TRUE',false,NULL,NULL),
('44000000-0000-4000-8101-000000020031','43000000-0000-4000-8101-000000020013',2,'FALSE',false,NULL,NULL),
('44000000-0000-4000-8101-000000020032','43000000-0000-4000-8101-000000020013',3,'NOT GIVEN',true,NULL,NULL),
('44000000-0000-4000-8101-000000030001','43000000-0000-4000-8101-000000030001',1,'i. The cost of rebuilding the old harbour wall',false,NULL,NULL),
('44000000-0000-4000-8101-000000030002','43000000-0000-4000-8101-000000030001',2,'ii. How a small fishing settlement acquired its first quay',false,NULL,NULL),
('44000000-0000-4000-8101-000000030003','43000000-0000-4000-8101-000000030001',3,'iii. A decline caused by new transport and changing ships',false,NULL,NULL),
('44000000-0000-4000-8101-000000030004','43000000-0000-4000-8101-000000030001',4,'iv. Fears about the effect of tourism on local life',false,NULL,NULL),
('44000000-0000-4000-8101-000000030005','43000000-0000-4000-8101-000000030001',5,'v. Evidence beneath the water comes to light',false,NULL,NULL),
('44000000-0000-4000-8101-000000030006','43000000-0000-4000-8101-000000030001',6,'vi. Competition between two rival ports',false,NULL,NULL),
('44000000-0000-4000-8101-000000030007','43000000-0000-4000-8101-000000030002',1,'i. The cost of rebuilding the old harbour wall',false,NULL,NULL),
('44000000-0000-4000-8101-000000030008','43000000-0000-4000-8101-000000030002',2,'ii. How a small fishing settlement acquired its first quay',false,NULL,NULL),
('44000000-0000-4000-8101-000000030009','43000000-0000-4000-8101-000000030002',3,'iii. A decline caused by new transport and changing ships',false,NULL,NULL),
('44000000-0000-4000-8101-000000030010','43000000-0000-4000-8101-000000030002',4,'iv. Fears about the effect of tourism on local life',false,NULL,NULL),
('44000000-0000-4000-8101-000000030011','43000000-0000-4000-8101-000000030002',5,'v. Evidence beneath the water comes to light',false,NULL,NULL),
('44000000-0000-4000-8101-000000030012','43000000-0000-4000-8101-000000030002',6,'vi. Competition between two rival ports',false,NULL,NULL),
('44000000-0000-4000-8101-000000030013','43000000-0000-4000-8101-000000030003',1,'i. The cost of rebuilding the old harbour wall',false,NULL,NULL),
('44000000-0000-4000-8101-000000030014','43000000-0000-4000-8101-000000030003',2,'ii. How a small fishing settlement acquired its first quay',false,NULL,NULL),
('44000000-0000-4000-8101-000000030015','43000000-0000-4000-8101-000000030003',3,'iii. A decline caused by new transport and changing ships',false,NULL,NULL),
('44000000-0000-4000-8101-000000030016','43000000-0000-4000-8101-000000030003',4,'iv. Fears about the effect of tourism on local life',false,NULL,NULL),
('44000000-0000-4000-8101-000000030017','43000000-0000-4000-8101-000000030003',5,'v. Evidence beneath the water comes to light',false,NULL,NULL),
('44000000-0000-4000-8101-000000030018','43000000-0000-4000-8101-000000030003',6,'vi. Competition between two rival ports',false,NULL,NULL),
('44000000-0000-4000-8101-000000030019','43000000-0000-4000-8101-000000030007',1,'A. Medieval period (before 1500)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030020','43000000-0000-4000-8101-000000030007',2,'B. Georgian period (1714–1830)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030021','43000000-0000-4000-8101-000000030007',3,'C. Victorian period (1837–1901)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030022','43000000-0000-4000-8101-000000030008',1,'A. Medieval period (before 1500)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030023','43000000-0000-4000-8101-000000030008',2,'B. Georgian period (1714–1830)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030024','43000000-0000-4000-8101-000000030008',3,'C. Victorian period (1837–1901)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030025','43000000-0000-4000-8101-000000030009',1,'A. Medieval period (before 1500)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030026','43000000-0000-4000-8101-000000030009',2,'B. Georgian period (1714–1830)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030027','43000000-0000-4000-8101-000000030009',3,'C. Victorian period (1837–1901)',false,NULL,NULL),
('44000000-0000-4000-8101-000000030028','43000000-0000-4000-8101-000000030014',1,'It will need more money than tourism can provide.',false,NULL,NULL),
('44000000-0000-4000-8101-000000030029','43000000-0000-4000-8101-000000030014',2,'Its value depends on keeping it a working place.',true,NULL,NULL),
('44000000-0000-4000-8101-000000030030','43000000-0000-4000-8101-000000030014',3,'Tourism will soon replace fishing completely.',false,NULL,NULL),
('44000000-0000-4000-8101-000000030031','43000000-0000-4000-8101-000000030014',4,'It should be returned to its eighteenth-century appearance.',false,NULL,NULL),
('44000000-0000-4000-8101-000000040001','43000000-0000-4000-8101-000000040001',1,'YES',false,NULL,NULL),
('44000000-0000-4000-8101-000000040002','43000000-0000-4000-8101-000000040001',2,'NO',true,NULL,NULL),
('44000000-0000-4000-8101-000000040003','43000000-0000-4000-8101-000000040001',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000040004','43000000-0000-4000-8101-000000040002',1,'YES',true,NULL,NULL),
('44000000-0000-4000-8101-000000040005','43000000-0000-4000-8101-000000040002',2,'NO',false,NULL,NULL),
('44000000-0000-4000-8101-000000040006','43000000-0000-4000-8101-000000040002',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000040007','43000000-0000-4000-8101-000000040003',1,'YES',false,NULL,NULL),
('44000000-0000-4000-8101-000000040008','43000000-0000-4000-8101-000000040003',2,'NO',false,NULL,NULL),
('44000000-0000-4000-8101-000000040009','43000000-0000-4000-8101-000000040003',3,'NOT GIVEN',true,NULL,NULL),
('44000000-0000-4000-8101-000000040010','43000000-0000-4000-8101-000000040004',1,'A. Dr Ines Calloway',false,NULL,NULL),
('44000000-0000-4000-8101-000000040011','43000000-0000-4000-8101-000000040004',2,'B. Professor Marcus Lindqvist',false,NULL,NULL),
('44000000-0000-4000-8101-000000040012','43000000-0000-4000-8101-000000040004',3,'C. Dr Priya Raman',false,NULL,NULL),
('44000000-0000-4000-8101-000000040013','43000000-0000-4000-8101-000000040005',1,'A. Dr Ines Calloway',false,NULL,NULL),
('44000000-0000-4000-8101-000000040014','43000000-0000-4000-8101-000000040005',2,'B. Professor Marcus Lindqvist',false,NULL,NULL),
('44000000-0000-4000-8101-000000040015','43000000-0000-4000-8101-000000040005',3,'C. Dr Priya Raman',false,NULL,NULL),
('44000000-0000-4000-8101-000000040016','43000000-0000-4000-8101-000000040006',1,'A. Dr Ines Calloway',false,NULL,NULL),
('44000000-0000-4000-8101-000000040017','43000000-0000-4000-8101-000000040006',2,'B. Professor Marcus Lindqvist',false,NULL,NULL),
('44000000-0000-4000-8101-000000040018','43000000-0000-4000-8101-000000040006',3,'C. Dr Priya Raman',false,NULL,NULL),
('44000000-0000-4000-8101-000000040019','43000000-0000-4000-8101-000000040007',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000040020','43000000-0000-4000-8101-000000040007',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000040021','43000000-0000-4000-8101-000000040007',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000040022','43000000-0000-4000-8101-000000040007',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000040023','43000000-0000-4000-8101-000000040007',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000040024','43000000-0000-4000-8101-000000040007',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000040025','43000000-0000-4000-8101-000000040007',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000040026','43000000-0000-4000-8101-000000040008',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000040027','43000000-0000-4000-8101-000000040008',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000040028','43000000-0000-4000-8101-000000040008',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000040029','43000000-0000-4000-8101-000000040008',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000040030','43000000-0000-4000-8101-000000040008',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000040031','43000000-0000-4000-8101-000000040008',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000040032','43000000-0000-4000-8101-000000040008',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000040033','43000000-0000-4000-8101-000000040013',1,'A',false,'/media/reading/level-trend-a.svg','Line graph that rises steadily from left to right.'),
('44000000-0000-4000-8101-000000040034','43000000-0000-4000-8101-000000040013',2,'B',false,'/media/reading/level-trend-b.svg','Line graph with two peaks, one early and one late, and a dip between them.'),
('44000000-0000-4000-8101-000000040035','43000000-0000-4000-8101-000000040013',3,'C',false,'/media/reading/level-trend-c.svg','Line graph with a single peak in the middle.'),
('44000000-0000-4000-8101-000000040036','43000000-0000-4000-8101-000000040013',4,'D',true,'/media/reading/level-trend-d.svg','Line graph that stays low and flat, then climbs sharply at the end.'),
('44000000-0000-4000-8101-000000040037','43000000-0000-4000-8101-000000040014',1,'A',false,'/media/reading/tray-layout-a.svg','Four trays stacked directly above one another in a single column.'),
('44000000-0000-4000-8101-000000040038','43000000-0000-4000-8101-000000040014',2,'B',false,'/media/reading/tray-layout-b.svg','Four trays placed side by side in one horizontal row.'),
('44000000-0000-4000-8101-000000040039','43000000-0000-4000-8101-000000040014',3,'C',true,'/media/reading/tray-layout-c.svg','Four trays arranged in a circle around a central point.'),
('44000000-0000-4000-8101-000000040040','43000000-0000-4000-8101-000000040014',4,'D',false,'/media/reading/tray-layout-d.svg','Four trays arranged like steps, each one higher and further right than the last.'),
('44000000-0000-4000-8101-000000050001','43000000-0000-4000-8101-000000050001',1,'i. Why teenagers need more sleep than adults',false,NULL,NULL),
('44000000-0000-4000-8101-000000050002','43000000-0000-4000-8101-000000050001',2,'ii. How the brain turns experience into lasting memory',false,NULL,NULL),
('44000000-0000-4000-8101-000000050003','43000000-0000-4000-8101-000000050001',3,'iii. Reasons to doubt that the evidence applies in everyday life',false,NULL,NULL),
('44000000-0000-4000-8101-000000050004','43000000-0000-4000-8101-000000050001',4,'iv. The effect of noise on sleeping patterns',false,NULL,NULL),
('44000000-0000-4000-8101-000000050005','43000000-0000-4000-8101-000000050001',5,'v. A change in how scientists view sleeping',false,NULL,NULL),
('44000000-0000-4000-8101-000000050006','43000000-0000-4000-8101-000000050001',6,'vi. A medical treatment for sleep disorders',false,NULL,NULL),
('44000000-0000-4000-8101-000000050007','43000000-0000-4000-8101-000000050002',1,'i. Why teenagers need more sleep than adults',false,NULL,NULL),
('44000000-0000-4000-8101-000000050008','43000000-0000-4000-8101-000000050002',2,'ii. How the brain turns experience into lasting memory',false,NULL,NULL),
('44000000-0000-4000-8101-000000050009','43000000-0000-4000-8101-000000050002',3,'iii. Reasons to doubt that the evidence applies in everyday life',false,NULL,NULL),
('44000000-0000-4000-8101-000000050010','43000000-0000-4000-8101-000000050002',4,'iv. The effect of noise on sleeping patterns',false,NULL,NULL),
('44000000-0000-4000-8101-000000050011','43000000-0000-4000-8101-000000050002',5,'v. A change in how scientists view sleeping',false,NULL,NULL),
('44000000-0000-4000-8101-000000050012','43000000-0000-4000-8101-000000050002',6,'vi. A medical treatment for sleep disorders',false,NULL,NULL),
('44000000-0000-4000-8101-000000050013','43000000-0000-4000-8101-000000050003',1,'i. Why teenagers need more sleep than adults',false,NULL,NULL),
('44000000-0000-4000-8101-000000050014','43000000-0000-4000-8101-000000050003',2,'ii. How the brain turns experience into lasting memory',false,NULL,NULL),
('44000000-0000-4000-8101-000000050015','43000000-0000-4000-8101-000000050003',3,'iii. Reasons to doubt that the evidence applies in everyday life',false,NULL,NULL),
('44000000-0000-4000-8101-000000050016','43000000-0000-4000-8101-000000050003',4,'iv. The effect of noise on sleeping patterns',false,NULL,NULL),
('44000000-0000-4000-8101-000000050017','43000000-0000-4000-8101-000000050003',5,'v. A change in how scientists view sleeping',false,NULL,NULL),
('44000000-0000-4000-8101-000000050018','43000000-0000-4000-8101-000000050003',6,'vi. A medical treatment for sleep disorders',false,NULL,NULL),
('44000000-0000-4000-8101-000000050019','43000000-0000-4000-8101-000000050004',1,'A. REM periods become longer towards the morning.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050020','43000000-0000-4000-8101-000000050004',2,'B. the volunteers learned unrelated word pairs rather than real study material.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050021','43000000-0000-4000-8101-000000050004',3,'C. the sleepers had to stay in the laboratory for a week.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050022','43000000-0000-4000-8101-000000050004',4,'D. the memories of the volunteers decayed more quickly.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050023','43000000-0000-4000-8101-000000050004',5,'E. the hippocampus stops working at night.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050024','43000000-0000-4000-8101-000000050004',6,'F. caffeine had been banned for all of the volunteers.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050025','43000000-0000-4000-8101-000000050005',1,'A. REM periods become longer towards the morning.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050026','43000000-0000-4000-8101-000000050005',2,'B. the volunteers learned unrelated word pairs rather than real study material.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050027','43000000-0000-4000-8101-000000050005',3,'C. the sleepers had to stay in the laboratory for a week.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050028','43000000-0000-4000-8101-000000050005',4,'D. the memories of the volunteers decayed more quickly.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050029','43000000-0000-4000-8101-000000050005',5,'E. the hippocampus stops working at night.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050030','43000000-0000-4000-8101-000000050005',6,'F. caffeine had been banned for all of the volunteers.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050031','43000000-0000-4000-8101-000000050014',1,'The volunteers were all young and healthy.',true,NULL,NULL),
('44000000-0000-4000-8101-000000050032','43000000-0000-4000-8101-000000050014',2,'The sleepers were woken during the night.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050033','43000000-0000-4000-8101-000000050014',3,'Staying awake all night may itself harm memory.',true,NULL,NULL),
('44000000-0000-4000-8101-000000050034','43000000-0000-4000-8101-000000050014',4,'The word pairs were too easy to remember.',false,NULL,NULL),
('44000000-0000-4000-8101-000000050035','43000000-0000-4000-8101-000000050014',5,'There were too few volunteers.',false,NULL,NULL),
('44000000-0000-4000-8101-000000060001','43000000-0000-4000-8101-000000060001',1,'YES',false,NULL,NULL),
('44000000-0000-4000-8101-000000060002','43000000-0000-4000-8101-000000060001',2,'NO',true,NULL,NULL),
('44000000-0000-4000-8101-000000060003','43000000-0000-4000-8101-000000060001',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000060004','43000000-0000-4000-8101-000000060002',1,'YES',true,NULL,NULL),
('44000000-0000-4000-8101-000000060005','43000000-0000-4000-8101-000000060002',2,'NO',false,NULL,NULL),
('44000000-0000-4000-8101-000000060006','43000000-0000-4000-8101-000000060002',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000060007','43000000-0000-4000-8101-000000060003',1,'A. Dr Nora Falk',false,NULL,NULL),
('44000000-0000-4000-8101-000000060008','43000000-0000-4000-8101-000000060003',2,'B. Dr Femi Adeyemi',false,NULL,NULL),
('44000000-0000-4000-8101-000000060009','43000000-0000-4000-8101-000000060003',3,'C. Callum Rae',false,NULL,NULL),
('44000000-0000-4000-8101-000000060010','43000000-0000-4000-8101-000000060004',1,'A. Dr Nora Falk',false,NULL,NULL),
('44000000-0000-4000-8101-000000060011','43000000-0000-4000-8101-000000060004',2,'B. Dr Femi Adeyemi',false,NULL,NULL),
('44000000-0000-4000-8101-000000060012','43000000-0000-4000-8101-000000060004',3,'C. Callum Rae',false,NULL,NULL),
('44000000-0000-4000-8101-000000060013','43000000-0000-4000-8101-000000060007',1,'A. Nests on cliff ledges',false,NULL,NULL),
('44000000-0000-4000-8101-000000060014','43000000-0000-4000-8101-000000060007',2,'B. Nests in burrows',false,NULL,NULL),
('44000000-0000-4000-8101-000000060015','43000000-0000-4000-8101-000000060007',3,'C. Nests among boulders',false,NULL,NULL),
('44000000-0000-4000-8101-000000060016','43000000-0000-4000-8101-000000060008',1,'A. Nests on cliff ledges',false,NULL,NULL),
('44000000-0000-4000-8101-000000060017','43000000-0000-4000-8101-000000060008',2,'B. Nests in burrows',false,NULL,NULL),
('44000000-0000-4000-8101-000000060018','43000000-0000-4000-8101-000000060008',3,'C. Nests among boulders',false,NULL,NULL),
('44000000-0000-4000-8101-000000060019','43000000-0000-4000-8101-000000060014',1,'A',false,'/media/reading/nest-chart-a.svg','Bar chart with four bars that get taller from left to right.'),
('44000000-0000-4000-8101-000000060020','43000000-0000-4000-8101-000000060014',2,'B',false,'/media/reading/nest-chart-b.svg','Bar chart with four bars that get shorter from left to right.'),
('44000000-0000-4000-8101-000000060021','43000000-0000-4000-8101-000000060014',3,'C',false,'/media/reading/nest-chart-c.svg','Bar chart in which the two middle bars are the tallest.'),
('44000000-0000-4000-8101-000000060022','43000000-0000-4000-8101-000000060014',4,'D',true,'/media/reading/nest-chart-d.svg','Bar chart in which the two outer bars are the tallest and the middle two are low.'),
('44000000-0000-4000-8101-000000070001','43000000-0000-4000-8101-000000070001',1,'TRUE',true,NULL,NULL),
('44000000-0000-4000-8101-000000070002','43000000-0000-4000-8101-000000070001',2,'FALSE',false,NULL,NULL),
('44000000-0000-4000-8101-000000070003','43000000-0000-4000-8101-000000070001',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000070004','43000000-0000-4000-8101-000000070002',1,'TRUE',false,NULL,NULL),
('44000000-0000-4000-8101-000000070005','43000000-0000-4000-8101-000000070002',2,'FALSE',true,NULL,NULL),
('44000000-0000-4000-8101-000000070006','43000000-0000-4000-8101-000000070002',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000070007','43000000-0000-4000-8101-000000070003',1,'TRUE',true,NULL,NULL),
('44000000-0000-4000-8101-000000070008','43000000-0000-4000-8101-000000070003',2,'FALSE',false,NULL,NULL),
('44000000-0000-4000-8101-000000070009','43000000-0000-4000-8101-000000070003',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000070010','43000000-0000-4000-8101-000000070004',1,'TRUE',false,NULL,NULL),
('44000000-0000-4000-8101-000000070011','43000000-0000-4000-8101-000000070004',2,'FALSE',false,NULL,NULL),
('44000000-0000-4000-8101-000000070012','43000000-0000-4000-8101-000000070004',3,'NOT GIVEN',true,NULL,NULL),
('44000000-0000-4000-8101-000000070013','43000000-0000-4000-8101-000000070005',1,'TRUE',false,NULL,NULL),
('44000000-0000-4000-8101-000000070014','43000000-0000-4000-8101-000000070005',2,'FALSE',true,NULL,NULL),
('44000000-0000-4000-8101-000000070015','43000000-0000-4000-8101-000000070005',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000070016','43000000-0000-4000-8101-000000070014',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000070017','43000000-0000-4000-8101-000000070014',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000070018','43000000-0000-4000-8101-000000070014',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000070019','43000000-0000-4000-8101-000000070014',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000070020','43000000-0000-4000-8101-000000070014',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000070021','43000000-0000-4000-8101-000000070014',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000070022','43000000-0000-4000-8101-000000070014',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000070023','43000000-0000-4000-8101-000000070015',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000070024','43000000-0000-4000-8101-000000070015',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000070025','43000000-0000-4000-8101-000000070015',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000070026','43000000-0000-4000-8101-000000070015',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000070027','43000000-0000-4000-8101-000000070015',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000070028','43000000-0000-4000-8101-000000070015',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000070029','43000000-0000-4000-8101-000000070015',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000070030','43000000-0000-4000-8101-000000070016',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000070031','43000000-0000-4000-8101-000000070016',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000070032','43000000-0000-4000-8101-000000070016',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000070033','43000000-0000-4000-8101-000000070016',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000070034','43000000-0000-4000-8101-000000070016',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000070035','43000000-0000-4000-8101-000000070016',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000070036','43000000-0000-4000-8101-000000070016',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000070037','43000000-0000-4000-8101-000000070017',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000070038','43000000-0000-4000-8101-000000070017',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000070039','43000000-0000-4000-8101-000000070017',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000070040','43000000-0000-4000-8101-000000070017',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000070041','43000000-0000-4000-8101-000000070017',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000070042','43000000-0000-4000-8101-000000070017',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000070043','43000000-0000-4000-8101-000000070017',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000070044','43000000-0000-4000-8101-000000070018',1,'A. Paragraph A',false,NULL,NULL),
('44000000-0000-4000-8101-000000070045','43000000-0000-4000-8101-000000070018',2,'B. Paragraph B',false,NULL,NULL),
('44000000-0000-4000-8101-000000070046','43000000-0000-4000-8101-000000070018',3,'C. Paragraph C',false,NULL,NULL),
('44000000-0000-4000-8101-000000070047','43000000-0000-4000-8101-000000070018',4,'D. Paragraph D',false,NULL,NULL),
('44000000-0000-4000-8101-000000070048','43000000-0000-4000-8101-000000070018',5,'E. Paragraph E',false,NULL,NULL),
('44000000-0000-4000-8101-000000070049','43000000-0000-4000-8101-000000070018',6,'F. Paragraph F',false,NULL,NULL),
('44000000-0000-4000-8101-000000070050','43000000-0000-4000-8101-000000070018',7,'G. Paragraph G',false,NULL,NULL),
('44000000-0000-4000-8101-000000070051','43000000-0000-4000-8101-000000070023',1,'They were used only in ancient Egypt.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070052','43000000-0000-4000-8101-000000070023',2,'They cannot be used in the dark or in cloudy weather.',true,NULL,NULL),
('44000000-0000-4000-8101-000000070053','43000000-0000-4000-8101-000000070023',3,'They were more accurate than water clocks.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070054','43000000-0000-4000-8101-000000070023',4,'They were replaced by mechanical clocks in the fourteenth century.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070055','43000000-0000-4000-8101-000000070024',1,'They invented the first time zones.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070056','43000000-0000-4000-8101-000000070024',2,'Their timetables required one standard time.',true,NULL,NULL),
('44000000-0000-4000-8101-000000070057','43000000-0000-4000-8101-000000070024',3,'They made pendulum clocks cheaper.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070058','43000000-0000-4000-8101-000000070024',4,'They paid for the research of Huygens.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070059','43000000-0000-4000-8101-000000070025',1,'It was the first clock to use a pendulum.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070060','43000000-0000-4000-8101-000000070025',2,'It kept accurate time on a moving ship.',true,NULL,NULL),
('44000000-0000-4000-8101-000000070061','43000000-0000-4000-8101-000000070025',3,'It was regulated by a quartz crystal.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070062','43000000-0000-4000-8101-000000070025',4,'It was built for the law courts.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070063','43000000-0000-4000-8101-000000070026',1,'Atomic clocks are too expensive to be useful.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070064','43000000-0000-4000-8101-000000070026',2,'Extreme precision in timekeeping has practical uses.',true,NULL,NULL),
('44000000-0000-4000-8101-000000070065','43000000-0000-4000-8101-000000070026',3,'Satellites will soon replace clocks.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070066','43000000-0000-4000-8101-000000070026',4,'The second should be redefined every decade.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070067','43000000-0000-4000-8101-000000070027',1,'i. Why working fewer hours may lead to better work',false,NULL,NULL),
('44000000-0000-4000-8101-000000070068','43000000-0000-4000-8101-000000070027',2,'ii. A concern that the benefits will not reach everyone',false,NULL,NULL),
('44000000-0000-4000-8101-000000070069','43000000-0000-4000-8101-000000070027',3,'iii. A possible environmental advantage that is still uncertain',false,NULL,NULL),
('44000000-0000-4000-8101-000000070070','43000000-0000-4000-8101-000000070027',4,'iv. How governments have punished firms that cut hours',false,NULL,NULL),
('44000000-0000-4000-8101-000000070071','43000000-0000-4000-8101-000000070027',5,'v. The rise of working from home',false,NULL,NULL),
('44000000-0000-4000-8101-000000070072','43000000-0000-4000-8101-000000070027',6,'vi. A comparison between pay in different countries',false,NULL,NULL),
('44000000-0000-4000-8101-000000070073','43000000-0000-4000-8101-000000070028',1,'i. Why working fewer hours may lead to better work',false,NULL,NULL),
('44000000-0000-4000-8101-000000070074','43000000-0000-4000-8101-000000070028',2,'ii. A concern that the benefits will not reach everyone',false,NULL,NULL),
('44000000-0000-4000-8101-000000070075','43000000-0000-4000-8101-000000070028',3,'iii. A possible environmental advantage that is still uncertain',false,NULL,NULL),
('44000000-0000-4000-8101-000000070076','43000000-0000-4000-8101-000000070028',4,'iv. How governments have punished firms that cut hours',false,NULL,NULL),
('44000000-0000-4000-8101-000000070077','43000000-0000-4000-8101-000000070028',5,'v. The rise of working from home',false,NULL,NULL),
('44000000-0000-4000-8101-000000070078','43000000-0000-4000-8101-000000070028',6,'vi. A comparison between pay in different countries',false,NULL,NULL),
('44000000-0000-4000-8101-000000070079','43000000-0000-4000-8101-000000070029',1,'i. Why working fewer hours may lead to better work',false,NULL,NULL),
('44000000-0000-4000-8101-000000070080','43000000-0000-4000-8101-000000070029',2,'ii. A concern that the benefits will not reach everyone',false,NULL,NULL),
('44000000-0000-4000-8101-000000070081','43000000-0000-4000-8101-000000070029',3,'iii. A possible environmental advantage that is still uncertain',false,NULL,NULL),
('44000000-0000-4000-8101-000000070082','43000000-0000-4000-8101-000000070029',4,'iv. How governments have punished firms that cut hours',false,NULL,NULL),
('44000000-0000-4000-8101-000000070083','43000000-0000-4000-8101-000000070029',5,'v. The rise of working from home',false,NULL,NULL),
('44000000-0000-4000-8101-000000070084','43000000-0000-4000-8101-000000070029',6,'vi. A comparison between pay in different countries',false,NULL,NULL),
('44000000-0000-4000-8101-000000070085','43000000-0000-4000-8101-000000070030',1,'YES',true,NULL,NULL),
('44000000-0000-4000-8101-000000070086','43000000-0000-4000-8101-000000070030',2,'NO',false,NULL,NULL),
('44000000-0000-4000-8101-000000070087','43000000-0000-4000-8101-000000070030',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000070088','43000000-0000-4000-8101-000000070031',1,'YES',false,NULL,NULL),
('44000000-0000-4000-8101-000000070089','43000000-0000-4000-8101-000000070031',2,'NO',true,NULL,NULL),
('44000000-0000-4000-8101-000000070090','43000000-0000-4000-8101-000000070031',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000070091','43000000-0000-4000-8101-000000070032',1,'YES',false,NULL,NULL),
('44000000-0000-4000-8101-000000070092','43000000-0000-4000-8101-000000070032',2,'NO',true,NULL,NULL),
('44000000-0000-4000-8101-000000070093','43000000-0000-4000-8101-000000070032',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000070094','43000000-0000-4000-8101-000000070033',1,'YES',true,NULL,NULL),
('44000000-0000-4000-8101-000000070095','43000000-0000-4000-8101-000000070033',2,'NO',false,NULL,NULL),
('44000000-0000-4000-8101-000000070096','43000000-0000-4000-8101-000000070033',3,'NOT GIVEN',false,NULL,NULL),
('44000000-0000-4000-8101-000000070097','43000000-0000-4000-8101-000000070034',1,'YES',false,NULL,NULL),
('44000000-0000-4000-8101-000000070098','43000000-0000-4000-8101-000000070034',2,'NO',false,NULL,NULL),
('44000000-0000-4000-8101-000000070099','43000000-0000-4000-8101-000000070034',3,'NOT GIVEN',true,NULL,NULL),
('44000000-0000-4000-8101-000000070100','43000000-0000-4000-8101-000000070035',1,'A. Dr Anneliese Brandt',false,NULL,NULL),
('44000000-0000-4000-8101-000000070101','43000000-0000-4000-8101-000000070035',2,'B. Professor Samuel Okoye',false,NULL,NULL),
('44000000-0000-4000-8101-000000070102','43000000-0000-4000-8101-000000070035',3,'C. Ingrid Halvorsen',false,NULL,NULL),
('44000000-0000-4000-8101-000000070103','43000000-0000-4000-8101-000000070035',4,'D. Dr Mei Tanaka',false,NULL,NULL),
('44000000-0000-4000-8101-000000070104','43000000-0000-4000-8101-000000070036',1,'A. Dr Anneliese Brandt',false,NULL,NULL),
('44000000-0000-4000-8101-000000070105','43000000-0000-4000-8101-000000070036',2,'B. Professor Samuel Okoye',false,NULL,NULL),
('44000000-0000-4000-8101-000000070106','43000000-0000-4000-8101-000000070036',3,'C. Ingrid Halvorsen',false,NULL,NULL),
('44000000-0000-4000-8101-000000070107','43000000-0000-4000-8101-000000070036',4,'D. Dr Mei Tanaka',false,NULL,NULL),
('44000000-0000-4000-8101-000000070108','43000000-0000-4000-8101-000000070037',1,'A. Dr Anneliese Brandt',false,NULL,NULL),
('44000000-0000-4000-8101-000000070109','43000000-0000-4000-8101-000000070037',2,'B. Professor Samuel Okoye',false,NULL,NULL),
('44000000-0000-4000-8101-000000070110','43000000-0000-4000-8101-000000070037',3,'C. Ingrid Halvorsen',false,NULL,NULL),
('44000000-0000-4000-8101-000000070111','43000000-0000-4000-8101-000000070037',4,'D. Dr Mei Tanaka',false,NULL,NULL),
('44000000-0000-4000-8101-000000070112','43000000-0000-4000-8101-000000070038',1,'A. Dr Anneliese Brandt',false,NULL,NULL),
('44000000-0000-4000-8101-000000070113','43000000-0000-4000-8101-000000070038',2,'B. Professor Samuel Okoye',false,NULL,NULL),
('44000000-0000-4000-8101-000000070114','43000000-0000-4000-8101-000000070038',3,'C. Ingrid Halvorsen',false,NULL,NULL),
('44000000-0000-4000-8101-000000070115','43000000-0000-4000-8101-000000070038',4,'D. Dr Mei Tanaka',false,NULL,NULL),
('44000000-0000-4000-8101-000000070116','43000000-0000-4000-8101-000000070039',1,'Enthusiastic',false,NULL,NULL),
('44000000-0000-4000-8101-000000070117','43000000-0000-4000-8101-000000070039',2,'Cautiously interested',true,NULL,NULL),
('44000000-0000-4000-8101-000000070118','43000000-0000-4000-8101-000000070039',3,'Strongly hostile',false,NULL,NULL),
('44000000-0000-4000-8101-000000070119','43000000-0000-4000-8101-000000070039',4,'Completely indifferent',false,NULL,NULL),
('44000000-0000-4000-8101-000000070120','43000000-0000-4000-8101-000000070040',1,'It proves that working hours should be reduced by law.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070121','43000000-0000-4000-8101-000000070040',2,'It is encouraging but not yet conclusive.',true,NULL,NULL),
('44000000-0000-4000-8101-000000070122','43000000-0000-4000-8101-000000070040',3,'It shows that firms lose money.',false,NULL,NULL),
('44000000-0000-4000-8101-000000070123','43000000-0000-4000-8101-000000070040',4,'It applies only to hospitals.',false,NULL,NULL)
ON CONFLICT ("Id") DO UPDATE SET
  "QuestionId" = EXCLUDED."QuestionId",
  "Idx" = EXCLUDED."Idx",
  "ContentMd" = EXCLUDED."ContentMd",
  "IsCorrect" = EXCLUDED."IsCorrect",
  "ImageUrl" = EXCLUDED."ImageUrl",
  "AltText" = EXCLUDED."AltText";

COMMIT;
